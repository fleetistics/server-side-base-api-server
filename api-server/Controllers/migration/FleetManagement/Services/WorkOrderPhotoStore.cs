using Microsoft.Extensions.Options;

namespace api_server.FleetManagement
{
	/// <summary>Where the work order photos are kept (configuration section <c>WorkOrders</c>).</summary>
	public sealed class WorkOrderPhotoOptions
	{
		public const string DefaultFolderName = "work-order-photos";

		/// <summary>
		/// Absolute path of the folder that holds the photo files. It is private: it must not be the media folder or inside it, and no web server may serve it.
		/// Not set: the <c>work-order-photos</c> folder next to <c>Media:UploadFolder</c>. It must be persistent, backed up and writable by the API, and shared when
		/// several API servers run. Without a usable folder the photo endpoints answer "unavailable" and the rest of the API is unaffected.
		/// </summary>
		public string? PhotoFolder { get; set; }

		/// <summary>The full path of the photo folder, or null with the reason when there is no usable one.</summary>
		public static string? Resolve(string? configuredFolder, string? mediaUploadFolder, out string? problem)
		{
			problem = null;
			var media = string.IsNullOrWhiteSpace(mediaUploadFolder) ? null : Full(mediaUploadFolder);
			var folder = !string.IsNullOrWhiteSpace(configuredFolder)
				? Full(configuredFolder)
				: media != null && Path.GetDirectoryName(media) is { Length: > 0 } parent ? Path.Combine(parent, DefaultFolderName) : null;
			if (folder == null)
			{
				problem = "WorkOrders:PhotoFolder is not set and cannot be derived from Media:UploadFolder.";
				return null;
			}
			// Ordinal ignoring case also on Linux: refusing a folder that only differs in case is the safe side.
			if (media != null && (folder.Equals(media, StringComparison.OrdinalIgnoreCase)
				|| folder.StartsWith(Path.EndsInDirectorySeparator(media) ? media : media + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
			{
				problem = "WorkOrders:PhotoFolder is the media folder or inside it, where files are served without sign-in.";
				return null;
			}
			return folder;
		}

		private static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
	}

	/// <summary>The photo files. The database holds their names, which the server makes.</summary>
	public interface IWorkOrderPhotoStore
	{
		/// <summary>False when no usable folder is configured; the other members must not be called then.</summary>
		bool Available { get; }

		/// <summary>Stores a new file. When it returns the file is complete: a half-written file is never visible under its name.</summary>
		Task WriteAsync(string fileName, byte[] content, CancellationToken cancellationToken);

		/// <summary>The file, or null when there is none.</summary>
		Stream? OpenRead(string fileName);

		/// <summary>Removes the file if it is there.</summary>
		void Delete(string fileName);
	}

	public sealed class FolderWorkOrderPhotoStore : IWorkOrderPhotoStore
	{
		public FolderWorkOrderPhotoStore(IOptions<WorkOrderPhotoOptions> options, IConfiguration configuration, ILogger<FolderWorkOrderPhotoStore> logger)
		{
			mFolder = WorkOrderPhotoOptions.Resolve(options.Value.PhotoFolder, configuration["Media:UploadFolder"], out var problem);
			if (problem != null) logger.LogError("Work order photos are unavailable: {Problem}", problem);
		}

		public bool Available => mFolder != null;

		public async Task WriteAsync(string fileName, byte[] content, CancellationToken cancellationToken)
		{
			var path = PathOf(fileName);
			Directory.CreateDirectory(mFolder!);
			var temp = path + ".tmp";
			try
			{
				await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
				{
					await stream.WriteAsync(content, cancellationToken);
				}
				File.Move(temp, path);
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
			var folder = mFolder ?? throw new InvalidOperationException("No photo folder.");
			var path = Path.GetFullPath(Path.Combine(folder, fileName));
			if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
			{
				throw new InvalidOperationException("The photo file path left the photo folder.");
			}
			return path;
		}

		private readonly string? mFolder;
	}
}
