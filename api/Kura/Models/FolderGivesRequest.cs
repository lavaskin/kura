using Kura.Data;

namespace Kura.Models;

public sealed record FolderGivesRequest(IReadOnlyList<TypedTagRequest>? Tags, IReadOnlyList<Rating>? Ratings, bool Inbox);
