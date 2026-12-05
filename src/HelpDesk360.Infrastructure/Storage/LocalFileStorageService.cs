using HelpDesk360.Application.Abstractions;
using Microsoft.Extensions.Configuration;

namespace HelpDesk360.Infrastructure.Storage;

public sealed class LocalFileStorageService : IFileStorageService
{
    private readonly string _rootDirectory;

    public LocalFileStorageService(IConfiguration configuration)
    {
        var configured = configuration["Storage:LocalAttachmentsPath"];
        _rootDirectory = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(AppContext.BaseDirectory, "uploads")
            : Path.GetFullPath(configured);
    }

    public async Task<string> SaveAsync(
        Guid ticketId,
        string safeFileName,
        Stream content,
        CancellationToken cancellationToken)
    {
        var ticketDir = Path.Combine(_rootDirectory, ticketId.ToString("N"));
        Directory.CreateDirectory(ticketDir);

        var extension = Path.GetExtension(safeFileName);
        var keyFileName = $"{Guid.NewGuid():N}{extension}";
        var storageKey = Path.Combine(ticketId.ToString("N"), keyFileName);
        var fullPath = Path.Combine(_rootDirectory, storageKey);

        await using var fileStream = new FileStream(
            fullPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);

        await content.CopyToAsync(fileStream, cancellationToken);
        return storageKey;
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_rootDirectory, storageKey));
        if (!fullPath.StartsWith(_rootDirectory, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("Invalid storage key path.");
        }

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Attachment file was not found in storage.", storageKey);
        }

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        return Task.FromResult(stream);
    }
}
