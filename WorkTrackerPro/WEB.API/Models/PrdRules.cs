namespace WEB.API.Models
{
    public static class PrdRules
    {
        public static bool IsTitleValid(string? title) => !string.IsNullOrWhiteSpace(title);
    }
}
