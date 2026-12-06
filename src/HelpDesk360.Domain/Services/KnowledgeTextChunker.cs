using System.Text.RegularExpressions;

namespace HelpDesk360.Domain.Services;

/// <summary>
/// Normalizes knowledge article text and splits it into overlapping chunks for RAG indexing.
/// </summary>
public static partial class KnowledgeTextChunker
{
    public const int DefaultChunkSize = 500;
    public const int DefaultOverlap = 100;

    public static string NormalizeText(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        var normalized = content.Replace("\r\n", "\n").Trim();
        normalized = MultiWhitespaceRegex().Replace(normalized, " ");
        return normalized.Trim();
    }

    public static IReadOnlyList<string> ChunkText(
        string content,
        int chunkSize = DefaultChunkSize,
        int overlap = DefaultOverlap)
    {
        if (chunkSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be positive.");
        }

        if (overlap < 0 || overlap >= chunkSize)
        {
            throw new ArgumentOutOfRangeException(nameof(overlap), "Overlap must be >= 0 and smaller than chunk size.");
        }

        var normalized = NormalizeText(content);
        if (normalized.Length == 0)
        {
            return [];
        }

        if (normalized.Length <= chunkSize)
        {
            return [normalized];
        }

        var chunks = new List<string>();
        var step = chunkSize - overlap;
        var index = 0;

        while (index < normalized.Length)
        {
            var length = Math.Min(chunkSize, normalized.Length - index);
            var end = index + length;

            // Snap backward to a word boundary when not at end of text
            if (end < normalized.Length)
            {
                var lastSpace = normalized.LastIndexOf(' ', end - 1, Math.Min(length, 80));
                if (lastSpace > index + (chunkSize / 2))
                {
                    length = lastSpace - index;
                }
            }

            var chunk = normalized.Substring(index, length).Trim();
            if (chunk.Length > 0)
            {
                chunks.Add(chunk);
            }

            if (index + length >= normalized.Length)
            {
                break;
            }

            index += Math.Max(1, Math.Min(step, length));
        }

        return chunks;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiWhitespaceRegex();
}
