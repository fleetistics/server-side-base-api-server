using System.IO.Compression;
using System.Text;

namespace api_server.MediaViewer
{
	/// <summary>
	/// A ZIP written straight to a stream that cannot seek and takes no synchronous write (a response body): one file at a time, nothing held whole,
	/// nothing compressed (the pictures and videos are compressed already).
	/// </summary>
	public sealed class MediaViewerZip : IAsyncDisposable
	{
		private const string MissingName = "Not available.txt";

		private readonly ZipArchive archive;
		private readonly DeferredWrites output;
		private readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase) { MissingName };

		private MediaViewerZip(ZipArchive archive, DeferredWrites output) => (this.archive, this.output) = (archive, output);

		public static async Task<MediaViewerZip> CreateAsync(Stream target, CancellationToken cancellationToken)
		{
			var output = new DeferredWrites(target);
			return new(await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: Encoding.UTF8, cancellationToken), output);
		}

		public async Task AddAsync(string name, Stream content, CancellationToken cancellationToken)
		{
			var entry = archive.CreateEntry(Unique(name), CompressionLevel.NoCompression);
			await using var stream = await entry.OpenAsync(cancellationToken);
			await content.CopyToAsync(stream, cancellationToken);
		}

		/// <summary>Names what could not be put in.</summary>
		public async Task AddMissingAsync(IReadOnlyList<string> missing, CancellationToken cancellationToken)
		{
			if (missing.Count == 0) return;
			var entry = archive.CreateEntry(MissingName, CompressionLevel.NoCompression);
			await using var stream = await entry.OpenAsync(cancellationToken);
			await stream.WriteAsync(Encoding.UTF8.GetBytes("These files are not available:\r\n" + string.Join("\r\n", missing) + "\r\n"), cancellationToken);
		}

		/// <summary>"WO-1001 photo.jpg": no path characters. A photo is stored as JPEG, so it ends in .jpg.</summary>
		public static string EntryName(string number, string originalName, bool photo)
		{
			var clean = new string(originalName.Select(c => char.IsControl(c) || "\\/:*?\"<>|".Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
			if (photo) clean = Path.GetFileNameWithoutExtension(clean) + ".jpg";
			return $"{number} {(clean.Length > 0 ? clean : "file")}";
		}

		private string Unique(string name)
		{
			var candidate = name;
			for (var n = 2; !names.Add(candidate); n++) candidate = $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}";
			return candidate;
		}

		/// <summary>Writes the end of the ZIP.</summary>
		public async ValueTask DisposeAsync()
		{
			await archive.DisposeAsync();
			await output.FlushAsync(CancellationToken.None);
		}

		/// <summary>
		/// ZipArchive writes its small records (after each entry, and some at the end) synchronously even through its asynchronous calls, which a response
		/// body refuses. Those bytes are held here and sent before the next asynchronous write. File contents always come asynchronously.
		/// </summary>
		private sealed class DeferredWrites(Stream target) : Stream
		{
			private readonly MemoryStream held = new();

			public override bool CanRead => false;
			public override bool CanSeek => false;
			public override bool CanWrite => true;
			public override long Length => throw new NotSupportedException();
			public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

			public override void Write(byte[] buffer, int offset, int count) => held.Write(buffer, offset, count);
			public override void Write(ReadOnlySpan<byte> buffer) => held.Write(buffer);
			public override void Flush() { }

			public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
				WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

			public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
			{
				await SendHeldAsync(cancellationToken);
				await target.WriteAsync(buffer, cancellationToken);
			}

			public override async Task FlushAsync(CancellationToken cancellationToken)
			{
				await SendHeldAsync(cancellationToken);
				await target.FlushAsync(cancellationToken);
			}

			private async ValueTask SendHeldAsync(CancellationToken cancellationToken)
			{
				if (held.Length == 0) return;
				await target.WriteAsync(held.GetBuffer().AsMemory(0, (int)held.Length), cancellationToken);
				held.SetLength(0);
			}

			public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
			public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
			public override void SetLength(long value) => throw new NotSupportedException();
		}
	}
}
