using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace api_server.MapIcons
{
	/// <summary>Settings of the icon file folder (configuration section <c>MapIcons</c>).</summary>
	public sealed class MapIconsOptions
	{
		/// <summary>The folder of the icon files inside the media folder, and the first segment of their URLs.</summary>
		public const string SubfolderName = MapIconFileKey.UrlFolder;

		/// <summary>
		/// Absolute path of the folder that holds the icon files (SVGs and PNG previews). Created on first use. Not set: the
		/// <c>map-icons</c> subfolder of <c>Media:UploadFolder</c>, so the files sit next to the other media and are served and backed up with
		/// them (see <see cref="Resolve"/>). Neither set: the icon endpoints answer "unavailable" and the rest of the API is unaffected.
		/// With several API servers it must be a folder they share.
		/// </summary>
		public string? Folder { get; set; }

		/// <summary>The configured folder, else the icon subfolder of the media folder, else null.</summary>
		public static string? Resolve(string? configuredFolder, string? mediaUploadFolder)
		{
			if (!string.IsNullOrWhiteSpace(configuredFolder))
			{
				return configuredFolder;
			}
			return string.IsNullOrWhiteSpace(mediaUploadFolder) ? null : Path.Combine(mediaUploadFolder, SubfolderName);
		}
	}

	/// <summary>
	/// The names icon files are stored under: the SHA-256 of the content as 64 lower-case hex characters plus <c>.svg</c> or <c>.png</c>.
	/// A name that does not look exactly like this is never turned into a path, which is what keeps every other file on the machine out of reach.
	/// </summary>
	public static class MapIconFileKey
	{
		/// <summary>
		/// Where the files are in the media folder and in a media URL: <c>{Media:BaseUrl}/map-icons/{key}</c>. Whatever serves the media folder
		/// serves these too; they are anonymous like the rest of the media.
		/// </summary>
		public const string UrlFolder = "map-icons";

		private static readonly Regex Pattern = new(@"^[0-9a-f]{64}\.(svg|png)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

		public static bool IsValid(string? key) => key != null && Pattern.IsMatch(key);

		/// <summary>The key a content is stored under, for <paramref name="extension"/> <c>svg</c> or <c>png</c>.</summary>
		public static string For(ReadOnlySpan<byte> content, string extension) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant() + "." + extension;

		/// <summary>The HTTP content type of a valid key's file.</summary>
		public static string ContentType(string key) => key.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "image/svg+xml";
	}

	/// <summary>The icon folder is not configured (<c>MapIcons:Folder</c>), so nothing can be stored or served. Endpoints answer 503.</summary>
	public sealed class MapIconStorageNotConfiguredException : InvalidOperationException
	{
		public MapIconStorageNotConfiguredException() : base("MapIcons:Folder is not configured.")
		{
		}
	}

	/// <summary>Where icon files live. The database holds only the keys (by their <see cref="MapIconFileKey"/> names), never the files.</summary>
	public interface IMapIconFileStore
	{
		/// <summary>
		/// Stores <paramref name="content"/> under <paramref name="fileKey"/>. The key must be the one <see cref="MapIconFileKey.For"/> gives for
		/// that content (an <see cref="ArgumentException"/> otherwise), so a key can never stand for other bytes. Storing the same key again
		/// is harmless. When it returns, the file is complete: a half-written file is never visible under a real key.
		/// </summary>
		Task PutAsync(string fileKey, byte[] content, CancellationToken cancellationToken);

		/// <summary>The file, or null when there is none or <paramref name="fileKey"/> is not a valid key (nothing on disk is touched then).</summary>
		Task<Stream?> OpenReadAsync(string fileKey, CancellationToken cancellationToken);

		Task<bool> ExistsAsync(string fileKey, CancellationToken cancellationToken);

		/// <summary>Removes the file. False when there was none or the key is not valid. Callers check that no row refers to the key first.</summary>
		Task<bool> DeleteAsync(string fileKey, CancellationToken cancellationToken);
	}

	/// <summary>The icon files in one folder of this machine (or of a share), named by <see cref="MapIconFileKey"/>.</summary>
	public sealed class FolderMapIconFileStore : IMapIconFileStore
	{
		private readonly IOptions<MapIconsOptions> mOptions;

		public FolderMapIconFileStore(IOptions<MapIconsOptions> options)
		{
			mOptions = options;
		}

		public async Task PutAsync(string fileKey, byte[] content, CancellationToken cancellationToken)
		{
			if (!MapIconFileKey.IsValid(fileKey))
			{
				throw new ArgumentException("Not a valid icon file key.", nameof(fileKey));
			}
			ArgumentNullException.ThrowIfNull(content);
			if (MapIconFileKey.For(content, fileKey[^3..]) != fileKey)
			{
				throw new ArgumentException("The key is not the hash of the content.", nameof(fileKey));
			}

			var folder = Folder();
			Directory.CreateDirectory(folder);
			var path = PathOf(folder, fileKey);

			// The same key is the same bytes, so a file of the right size is already what we would write. A file of another size is a
			// leftover of something broken and is replaced.
			if (File.Exists(path) && new FileInfo(path).Length == content.Length)
			{
				return;
			}

			// Written under a temporary name in the same folder and renamed, so nobody ever reads a half-written file under the real name.
			var temp = Path.Combine(folder, fileKey + "." + Guid.NewGuid().ToString("N") + ".tmp");
			try
			{
				await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
				{
					await stream.WriteAsync(content, cancellationToken);
				}
				try
				{
					File.Move(temp, path, overwrite: true);
				}
				catch (IOException) when (File.Exists(path) && new FileInfo(path).Length == content.Length)
				{
					// Another request stored the same bytes at the same moment and is reading or just renamed; the file is there and right.
				}
			}
			finally
			{
				if (File.Exists(temp))
				{
					File.Delete(temp);
				}
			}
		}

		public Task<Stream?> OpenReadAsync(string fileKey, CancellationToken cancellationToken)
		{
			if (!MapIconFileKey.IsValid(fileKey))
			{
				return Task.FromResult<Stream?>(null);
			}
			var path = PathOf(Folder(), fileKey);
			try
			{
				// Shared with writers and deleters, so serving a file never blocks a replace or a cleanup.
				return Task.FromResult<Stream?>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan));
			}
			catch (FileNotFoundException)
			{
				return Task.FromResult<Stream?>(null);
			}
			catch (DirectoryNotFoundException)
			{
				return Task.FromResult<Stream?>(null);
			}
		}

		public Task<bool> ExistsAsync(string fileKey, CancellationToken cancellationToken) =>
			Task.FromResult(MapIconFileKey.IsValid(fileKey) && File.Exists(PathOf(Folder(), fileKey)));

		public Task<bool> DeleteAsync(string fileKey, CancellationToken cancellationToken)
		{
			if (!MapIconFileKey.IsValid(fileKey))
			{
				return Task.FromResult(false);
			}
			var path = PathOf(Folder(), fileKey);
			if (!File.Exists(path))
			{
				return Task.FromResult(false);
			}
			File.Delete(path);
			return Task.FromResult(true);
		}

		private string Folder()
		{
			var folder = mOptions.Value.Folder;
			if (string.IsNullOrWhiteSpace(folder))
			{
				throw new MapIconStorageNotConfiguredException();
			}
			// Without a trailing separator, so the containment check in PathOf compares like with like.
			return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
		}

		/// <summary>
		/// The key is already known to be 64 hex characters and an extension, so it can't hold a separator or "..". The containment check
		/// is a second lock on the same door, the way the media upload does it.
		/// </summary>
		private static string PathOf(string folder, string fileKey)
		{
			var path = Path.GetFullPath(Path.Combine(folder, fileKey));
			if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
			{
				throw new InvalidOperationException("The icon file path left the icon folder.");
			}
			return path;
		}
	}
}
