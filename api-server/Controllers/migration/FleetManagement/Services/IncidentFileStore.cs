using Microsoft.Extensions.Options;

namespace api_server.FleetManagement
{
	/// <summary>Where the incident files are kept (configuration section <c>Incidents</c>).</summary>
	public sealed class IncidentFileOptions
	{
		public const string DefaultFolderName = "incident-files";

		/// <summary>
		/// Absolute path of the folder that holds the incident files. It is private: it must not be the media folder or inside it, and no web server may serve it.
		/// Not set: the <c>incident-files</c> folder next to <c>Media:UploadFolder</c>. It must be persistent, backed up and writable by the API, and shared when
		/// several API servers run. Without a usable folder the file endpoints answer "unavailable" and the rest of the API is unaffected.
		/// </summary>
		public string? FileFolder { get; set; }
	}

	/// <summary>The incident files. The database holds their names, which the server makes. A video does not fit in memory, so everything is streamed.</summary>
	public interface IIncidentFileStore
	{
		/// <summary>False when no usable folder is configured; the other members must not be called then.</summary>
		bool Available { get; }

		/// <summary>
		/// Stores a new file from its first bytes and the rest of a stream, and returns its size; null when it has more than <paramref name="maxBytes"/>. A file that is
		/// too large, broken off or cancelled leaves nothing.
		/// </summary>
		Task<long?> WriteAsync(string fileName, ReadOnlyMemory<byte> start, Stream rest, long maxBytes, CancellationToken cancellationToken);

		/// <summary>The file, or null when there is none.</summary>
		Stream? OpenRead(string fileName);

		/// <summary>Removes the file if it is there.</summary>
		void Delete(string fileName);
	}

	public sealed class FolderIncidentFileStore : IIncidentFileStore
	{
		public FolderIncidentFileStore(IOptions<IncidentFileOptions> options, IConfiguration configuration, ILogger<FolderIncidentFileStore> logger)
		{
			var media = configuration["Media:UploadFolder"];
			var folder = options.Value.FileFolder;
			if (string.IsNullOrWhiteSpace(folder) && !string.IsNullOrWhiteSpace(media)
				&& Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(media))) is { Length: > 0 } parent)
			{
				folder = Path.Combine(parent, IncidentFileOptions.DefaultFolderName);
			}
			// The work order photo rule: never the media folder or inside it.
			mFolder = string.IsNullOrWhiteSpace(folder) ? null : WorkOrderPhotoOptions.Resolve(folder, media, out _);
			if (mFolder == null) logger.LogError("Incident files are unavailable: set Incidents:FileFolder to a folder outside Media:UploadFolder.");
		}

		public bool Available => mFolder != null;

		public async Task<long?> WriteAsync(string fileName, ReadOnlyMemory<byte> start, Stream rest, long maxBytes, CancellationToken cancellationToken)
		{
			if (start.Length > maxBytes) return null;
			var path = PathOf(fileName);
			Directory.CreateDirectory(mFolder!);
			var temp = path + ".tmp";
			try
			{
				long size = start.Length;
				await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
				{
					await stream.WriteAsync(start, cancellationToken);
					var block = new byte[81920];
					int read;
					while ((read = await rest.ReadAsync(block, cancellationToken)) > 0)
					{
						size += read;
						if (size > maxBytes) return null;
						await stream.WriteAsync(block.AsMemory(0, read), cancellationToken);
					}
					stream.Flush(flushToDisk: true);
				}
				File.Move(temp, path);
				return size;
			}
			finally
			{
				if (File.Exists(temp)) File.Delete(temp);
			}
		}

		public Stream? OpenRead(string fileName)
		{
			try
			{
				return new FileStream(PathOf(fileName), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
			}
			catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
			{
				return null;
			}
		}

		public void Delete(string fileName)
		{
			var path = PathOf(fileName);
			if (File.Exists(path)) File.Delete(path);
		}

		private string PathOf(string fileName)
		{
			var folder = mFolder ?? throw new InvalidOperationException("No incident folder.");
			var path = Path.GetFullPath(Path.Combine(folder, fileName));
			if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
			{
				throw new InvalidOperationException("The incident file path left the incident folder.");
			}
			return path;
		}

		private readonly string? mFolder;
	}
}
