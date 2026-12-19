using Kura.Data;

namespace Kura.Models;

public sealed record ImageListRequest(ImageSort? Sort, int? Seed, MediaType[]? Media, bool? Archived, int? Tag, string? Q, bool? Safe);
