using Kura.Data;
using Kura.Models;

namespace Kura.Search;

public enum TermMode
{
	Required,
	Excluded,
	Either,
}

public enum NumberField
{
	Width,
	Height,
	Size,
	TagCount,
}

public abstract record Condition;

public sealed record TagCondition(string Name) : Condition;

public sealed record WildcardCondition(string Pattern) : Condition;

public sealed record RatingCondition(IReadOnlyList<Rating> Ratings) : Condition;

public sealed record ArchivedCondition(bool Archived) : Condition;

public sealed record DuplicatesCondition : Condition;

public sealed record SuggestionsCondition : Condition;

public sealed record MediaCondition(IReadOnlyList<MediaType> Types) : Condition;

public sealed record NumberCondition(NumberField Field, long? Min, long? Max) : Condition;

public sealed record FolderCondition(string Folder) : Condition;

public sealed record FileCondition(string Pattern) : Condition;

public sealed record SetCondition(bool InSet) : Condition;

public sealed record SimilarCondition(int ImageId) : Condition;

public sealed record SearchTerm(string Text, TermMode Mode, Condition Condition)
{
	public string WithoutOperator => Mode == TermMode.Required ? Text : Text[1..];
}

public sealed record SearchQuery(IReadOnlyList<SearchTerm> Terms, ImageSort? Order);
