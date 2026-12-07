namespace Andhrimnir.Server;

internal sealed class MenuPhotos(IWebHostEnvironment environment, IConfiguration configuration, ILogger<MenuPhotos> logger)
{
    private readonly string _directory = Path.GetFullPath(
        configuration["MenuPhotosPath"] ?? "App_Data/menu-photos", environment.ContentRootPath);

    public string CreatePath(string fileName)
    {
        Directory.CreateDirectory(_directory);
        return Path.Combine(_directory, fileName);
    }

    public Stream? Open(string fileName)
    {
        try
        {
            return new FileStream(Path.Combine(_directory, fileName), FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public void Delete(string? fileName)
    {
        if (fileName is null)
            return;

        try
        {
            File.Delete(Path.Combine(_directory, fileName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not delete menu photo {PhotoFileName}.", fileName);
        }
    }
}
