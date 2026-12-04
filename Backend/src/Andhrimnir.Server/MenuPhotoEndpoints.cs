using System.Security.Claims;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using ImageMagick;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace Andhrimnir.Server;

internal static class MenuPhotoEndpoints
{
    private const int MaxUploadBytes = 5 * 1024 * 1024;
    private const long MaxInputPixels = 16_000_000;
    private const uint MaxPhotoSide = 1200;

    public static async Task<IResult> GetPhoto(int id, ClaimsPrincipal user, HttpResponse response,
        AndhrimnirDbContext db, MenuPhotos photos, CancellationToken ct)
    {
        var canManage = MenuEndpoints.CanManage(user);
        var fileName = await db.MenuItems.Where(item => item.Id == id && (canManage || item.IsActive))
            .Select(item => item.PhotoFileName).SingleOrDefaultAsync(ct);
        if (fileName is null || photos.Open(fileName) is not { } photo)
            return Results.NotFound();

        response.Headers.CacheControl = "private, no-store";
        return Results.File(photo, "image/webp");
    }

    public static async Task<IResult> SavePhoto(
        int id, HttpRequest request, AndhrimnirDbContext db, MenuPhotos photos, CancellationToken ct)
    {
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType))
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

        var format = contentType.MediaType.Value?.ToLowerInvariant() switch
        {
            "image/jpeg" => MagickFormat.Jpeg,
            "image/png" => MagickFormat.Png,
            "image/webp" => MagickFormat.WebP,
            _ => MagickFormat.Unknown
        };
        if (format == MagickFormat.Unknown)
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

        var item = await FindItem(id, db, ct);
        if (item is null)
            return Results.NotFound();

        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        if (request.ContentLength > MaxUploadBytes)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        while (await request.Body.ReadAsync(chunk, ct) is var length and > 0)
        {
            if (buffer.Length + length > MaxUploadBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            buffer.Write(chunk, 0, length);
        }

        using var image = new MagickImage();
        if (!await ReadPhoto(image, buffer, format, ct))
            return Results.BadRequest("Geef een geldige JPEG-, PNG- of WebP-foto van maximaal 16 megapixels op.");

        var fileName = $"{Guid.NewGuid():N}.webp";
        var stored = false;
        try
        {
            await image.WriteAsync(photos.CreatePath(fileName), MagickFormat.WebP, ct);
            stored = await CurrentPhoto(db, item)
                .ExecuteUpdateAsync(update => update.SetProperty(value => value.PhotoFileName, fileName)) == 1;
            if (!stored)
                return Results.Conflict("Het item of de foto is intussen gewijzigd.");
        }
        finally
        {
            if (!stored)
                photos.Delete(fileName);
        }

        photos.Delete(item.PhotoFileName);
        return Results.NoContent();
    }

    public static async Task<IResult> DeletePhoto(int id, AndhrimnirDbContext db, MenuPhotos photos, CancellationToken ct)
    {
        var item = await FindItem(id, db, ct);
        if (item is null)
            return Results.NotFound();
        if (item.PhotoFileName is null)
            return Results.NoContent();
        if (await CurrentPhoto(db, item).ExecuteUpdateAsync(update =>
            update.SetProperty(value => value.PhotoFileName, (string?)null), ct) == 0)
            return Results.Conflict("Het item of de foto is intussen gewijzigd.");

        photos.Delete(item.PhotoFileName);
        return Results.NoContent();
    }

    public static async Task<IResult> DeleteItem(int id, AndhrimnirDbContext db, MenuPhotos photos, CancellationToken ct)
    {
        var item = await FindItem(id, db, ct);
        if (item is null)
            return Results.NotFound();
        if (await CurrentPhoto(db, item).ExecuteDeleteAsync(ct) == 0)
            return Results.Conflict("Het item of de foto is intussen gewijzigd.");

        photos.Delete(item.PhotoFileName);
        return Results.NoContent();
    }

    private static Task<MenuItem?> FindItem(int id, AndhrimnirDbContext db, CancellationToken ct) =>
        db.MenuItems.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);

    private static IQueryable<MenuItem> CurrentPhoto(AndhrimnirDbContext db, MenuItem item) =>
        db.MenuItems.Where(value => value.Id == item.Id && value.PhotoFileName == item.PhotoFileName);

    private static async Task<bool> ReadPhoto(
        MagickImage image, MemoryStream buffer, MagickFormat format, CancellationToken ct)
    {
        try
        {
            var settings = new MagickReadSettings { Format = format, FrameIndex = 0, FrameCount = 1 };
            buffer.Position = 0;
            await image.PingAsync(buffer, settings, ct);
            if ((long)image.Width * image.Height > MaxInputPixels)
                return false;

            buffer.Position = 0;
            await image.ReadAsync(buffer, settings, ct);
            image.AutoOrient();
            if (image.Width > MaxPhotoSide || image.Height > MaxPhotoSide)
                image.Resize(MaxPhotoSide, MaxPhotoSide);
            image.Strip();
            image.Quality = 80;
            return true;
        }
        catch (MagickException)
        {
            return false;
        }
    }
}
