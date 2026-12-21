namespace Kura.Models;

public sealed record TidyRenameResponse(int TagId, string Tag, string From, string To, int Files, string Alias, string? CantKeep);
