using System.Linq.Expressions;

namespace Kura.Search;

public static class Predicates
{
	public static Expression<Func<T, bool>> Not<T>(Expression<Func<T, bool>> predicate) =>
		Expression.Lambda<Func<T, bool>>(Expression.Not(predicate.Body), predicate.Parameters);

	public static Expression<Func<T, bool>> Any<T>(IReadOnlyList<Expression<Func<T, bool>>> predicates)
	{
		var parameter = predicates[0].Parameters[0];
		var body = predicates[0].Body;
		foreach (var predicate in predicates.Skip(1))
		{
			body = Expression.OrElse(body, new Rebind(predicate.Parameters[0], parameter).Visit(predicate.Body));
		}

		return Expression.Lambda<Func<T, bool>>(body, parameter);
	}

	public static Expression<Func<T, bool>> Between<T>(Expression<Func<T, long>> value, long? min, long? max)
	{
		Expression? within = null;
		if (min is { } low)
		{
			within = Expression.GreaterThanOrEqual(value.Body, Captured(low));
		}

		if (max is { } high)
		{
			var below = Expression.LessThanOrEqual(value.Body, Captured(high));
			within = within is null ? below : Expression.AndAlso(within, below);
		}

		return Expression.Lambda<Func<T, bool>>(within ?? Expression.Constant(true), value.Parameters);
	}

	public static MemberExpression Captured<T>(T value) =>
		Expression.Property(Expression.Constant(new Box<T>(value)), nameof(Box<T>.Value));

	private sealed record Box<T>(T Value);

	private sealed class Rebind(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
	{
		protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
	}
}
