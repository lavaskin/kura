using Kura.Models;
using Kura.Tags;
using Microsoft.AspNetCore.Mvc;

namespace Kura.Controllers;

[ApiController]
[Route("api/libraries/{libraryId}/buckets")]
public sealed class BucketsController(BucketService buckets) : ControllerBase
{
	[HttpGet]
	public Task<IReadOnlyList<BucketResponse>> List(string libraryId, CancellationToken cancellation) =>
		buckets.ListAsync(libraryId, cancellation);

	[HttpPost]
	public Task<IReadOnlyList<BucketResponse>> Add(string libraryId, AddBucketRequest request, CancellationToken cancellation) =>
		buckets.AddAsync(libraryId, request, cancellation);

	[HttpDelete("{tagId:int}")]
	public Task<IReadOnlyList<BucketResponse>> Remove(string libraryId, int tagId, CancellationToken cancellation) =>
		buckets.RemoveAsync(libraryId, tagId, cancellation);
}
