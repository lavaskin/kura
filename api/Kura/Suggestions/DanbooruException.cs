namespace Kura.Suggestions;

public sealed class DanbooruException(string message, Exception? inner = null) : Exception(message, inner);
