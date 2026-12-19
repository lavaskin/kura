using Kura.Data;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Models;

public sealed record ImageListRequest(
	ImageSort? Sort,
	int? Seed,
	MediaType[]? Media,
	bool? Archived,
	int? Tag,
	[FromQuery(Name = "q")] string? Search,
	bool Safe = false);
