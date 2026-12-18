using Kura.Data;

namespace Kura.Models;

public sealed record ChangeImagesRequest(IReadOnlyList<int>? Ids, bool? Archived, Rating? Rating);
