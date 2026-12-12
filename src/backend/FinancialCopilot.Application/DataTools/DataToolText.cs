namespace FinancialCopilot.Application.DataTools;

/// <summary>Text shown to data-tool callers.</summary>
public static class DataToolText
{
    /// <summary>
    /// TSETMC stores symbols and names with Arabic yeh/kaf (ي ك); callers and other screeners use the Persian letters
    /// (ی ک). Answers use the Persian letters so symbols compare equal to what a user types.
    /// </summary>
    public static string PersianLetters(string text) =>
        string.IsNullOrEmpty(text)
            ? text
            : text.Replace('ي', 'ی').Replace('ك', 'ک').Replace('ى', 'ی');
}
