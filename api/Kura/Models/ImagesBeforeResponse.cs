using Kura.Data;

namespace Kura.Models;

public sealed record ImagesBeforeResponse(IReadOnlyList<int> Ids, bool? Archived, Rating? Rating);
