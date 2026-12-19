using Kura.Data;

namespace Kura.Folders;

public static class Ratings
{
	public static RatingSet SetOf(Rating rating) => rating == Rating.Unrated ? RatingSet.None : (RatingSet)(1 << ((int)rating - 1));

	public static RatingSet SetOf(IEnumerable<Rating> ratings) => ratings.Aggregate(RatingSet.None, (set, rating) => set | SetOf(rating));

	public static IReadOnlyList<Rating> Listed(RatingSet ratings) =>
		[.. Enum.GetValues<Rating>().Where(rating => rating != Rating.Unrated && ratings.HasFlag(SetOf(rating)))];

	public static Rating Lowest(RatingSet ratings) => Listed(ratings) is [var lowest, ..] ? lowest : Rating.Unrated;
}
