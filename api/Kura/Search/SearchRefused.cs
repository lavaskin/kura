using Kura.Http;

namespace Kura.Search;

public static class SearchRefused
{
	public static RefusedException Because(string why) => RefusedException.BadRequest($"Couldn't search: {why}");
}
