using Kura.Data;

namespace Kura.Models;

public sealed record FolderGivesResponse(IReadOnlyList<TypedTagResponse> Tags, IReadOnlyList<Rating> Ratings, bool Inbox);
