using Kura.Data;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed record Implication(int Tag, int Implies);

public sealed record Merging(TagGraph Graph, IReadOnlyList<Implication> Moved, IReadOnlyList<int>? Loop);

public sealed class TagGraph
{
	private readonly Dictionary<int, HashSet<int>> _parents = [];
	private readonly Dictionary<int, HashSet<int>> _children = [];

	public TagGraph(IEnumerable<Implication> implications)
	{
		foreach (var implication in implications)
		{
			Add(implication);
		}
	}

	public static async Task<TagGraph> OfLibraryAsync(LibraryDb db, CancellationToken cancellation) =>
		new(await db.TagImplications.Select(i => new Implication(i.TagId, i.ImpliedTagId)).ToListAsync(cancellation));

	public IEnumerable<Implication> Implications =>
		_parents.SelectMany(tag => tag.Value.Select(parent => new Implication(tag.Key, parent)));

	public bool Has(Implication implication) =>
		_parents.TryGetValue(implication.Tag, out var parents) && parents.Contains(implication.Implies);

	public void Add(Implication implication)
	{
		Edges(_parents, implication.Tag).Add(implication.Implies);
		Edges(_children, implication.Implies).Add(implication.Tag);
	}

	public void Remove(Implication implication)
	{
		Edges(_parents, implication.Tag).Remove(implication.Implies);
		Edges(_children, implication.Implies).Remove(implication.Tag);
	}

	public void RemoveTag(int tag)
	{
		foreach (int parent in Edges(_parents, tag).ToList())
		{
			Remove(new Implication(tag, parent));
		}

		foreach (int child in Edges(_children, tag).ToList())
		{
			Remove(new Implication(child, tag));
		}
	}

	public HashSet<int> ImpliedBy(IEnumerable<int> tags) => Reachable(_parents, tags);

	public HashSet<int> MostSpecific(IEnumerable<int> tags)
	{
		var specific = tags.ToHashSet();
		specific.ExceptWith(ImpliedBy(specific));
		return specific;
	}

	public ILookup<int, int> Implying(IEnumerable<int> given) =>
		given
			.SelectMany(tag => ImpliedBy([tag]).Select(implied => (Implied: implied, By: tag)))
			.ToLookup(pair => pair.Implied, pair => pair.By);

	public HashSet<int> AndImplying(int tag)
	{
		var tags = Reachable(_children, [tag]);
		tags.Add(tag);
		return tags;
	}

	public HashSet<int> CantBecomeParentsOf(int tag)
	{
		var tags = AndImplying(tag);
		tags.UnionWith(Edges(_parents, tag));
		return tags;
	}

	public HashSet<int> CantBecomeChildrenOf(int tag)
	{
		var tags = ImpliedBy([tag]);
		tags.Add(tag);
		tags.UnionWith(Edges(_children, tag));
		return tags;
	}

	public IReadOnlyList<int>? LoopIfAdded(Implication implication) =>
		PathBetween(implication.Implies, implication.Tag) is { } back ? [implication.Tag, .. back] : null;

	public Merging Merge(int from, int into)
	{
		var moved = new List<Implication>();
		foreach (int parent in Edges(_parents, from).Where(parent => parent != into))
		{
			moved.Add(new Implication(into, parent));
		}

		foreach (int child in Edges(_children, from).Where(child => child != into))
		{
			moved.Add(new Implication(child, into));
		}

		moved.RemoveAll(Has);
		var merged = new TagGraph(Implications.Where(i => i.Tag != from && i.Implies != from).Concat(moved));
		var loop = Edges(merged._parents, into)
			.Select(parent => merged.PathBetween(parent, into))
			.FirstOrDefault(path => path is not null);
		return new Merging(merged, moved, loop is null ? null : [into, .. loop]);
	}

	private List<int>? PathBetween(int from, int to)
	{
		var cameFrom = new Dictionary<int, int> { [from] = from };
		var queue = new Queue<int>([from]);
		while (queue.TryDequeue(out int tag))
		{
			if (tag == to)
			{
				var path = new List<int> { to };
				while (path[^1] != from)
				{
					path.Add(cameFrom[path[^1]]);
				}

				path.Reverse();
				return path;
			}

			foreach (int parent in Edges(_parents, tag))
			{
				if (cameFrom.TryAdd(parent, tag))
				{
					queue.Enqueue(parent);
				}
			}
		}

		return null;
	}

	private static HashSet<int> Reachable(Dictionary<int, HashSet<int>> edges, IEnumerable<int> from)
	{
		var reached = new HashSet<int>();
		var stack = new Stack<int>(from);
		while (stack.TryPop(out int tag))
		{
			if (!edges.TryGetValue(tag, out var next))
			{
				continue;
			}

			foreach (int other in next)
			{
				if (reached.Add(other))
				{
					stack.Push(other);
				}
			}
		}

		return reached;
	}

	private static HashSet<int> Edges(Dictionary<int, HashSet<int>> edges, int tag)
	{
		if (!edges.TryGetValue(tag, out var set))
		{
			set = [];
			edges[tag] = set;
		}

		return set;
	}
}
