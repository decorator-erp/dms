namespace Projects.Domain;

/// <summary>A reject used to replace a stage's or task's notes with the reason, losing what the office had
/// written. The reason is now added under the existing notes. The column holds 2000 characters, so the oldest
/// text is dropped first when the two together would not fit.</summary>
internal static class WorkNotes
{
    public const int MaxLength = 2000;

    public static string AppendRejection(string? notes, string reason)
    {
        string entry = $"Rejected: {reason}";
        string combined = string.IsNullOrWhiteSpace(notes) ? entry : $"{notes}\n\n{entry}";
        return combined.Length <= MaxLength ? combined : combined[^MaxLength..];
    }
}
