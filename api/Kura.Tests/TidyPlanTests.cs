using Kura.Folders;

namespace Kura.Tests;

public sealed class TidyPlanTests
{
	[Fact]
	public void The_folders_left_empty_are_those_whose_every_entry_moves_out_or_is_left_empty_too_but_never_an_inbox()
	{
		var moves = new List<PlannedMove>
		{
			new(1, 1, "genshin/raiden/_lewd/a.png", "genshin/raiden"),
			new(2, 2, "genshin/raiden/bikini-four/b.png", "genshin/raiden"),
			new(3, 3, "minah/_lewd/c.png", Places.Unsorted),
			new(4, 4, "minah/d.png", Places.Unsorted),
			new(5, 5, "_tosort/e.png", "genshin/raiden"),
		};
		var disk = new Dictionary<string, IReadOnlyCollection<string>>
		{
			["genshin"] = ["raiden"],
			["genshin/raiden"] = ["_lewd", "bikini-four", "e.png"],
			["genshin/raiden/_lewd"] = ["a.png"],
			["genshin/raiden/bikini-four"] = ["b.png", "notes.txt"],
			["minah"] = ["_lewd", "d.png"],
			["minah/_lewd"] = ["c.png"],
			["_tosort"] = ["e.png"],
		};

		Assert.Equal(["genshin/raiden/_lewd", "minah", "minah/_lewd"], TidyPlan.LeftEmpty(moves, disk.GetValueOrDefault, folder => folder == "_tosort", _ => false));
		Assert.Equal(["unsorted"], TidyPlan.NewFolders(moves, disk.ContainsKey, _ => false));
	}

	[Fact]
	public void A_folder_with_a_file_in_its_way_is_listed_as_that_rather_than_as_new_regression_the_summary_promised_a_folder_it_couldnt_make()
	{
		var moves = new List<PlannedMove>
		{
			new(1, 1, "_tosort/a.png", "genshin/klee"),
			new(2, 2, "_tosort/b.png", "genshin/klee"),
			new(3, 3, "_tosort/c.png", "ff7/tifa lockhart"),
			new(4, 4, "_tosort/d.png", "genshin/raiden"),
		};
		string[] folders = ["genshin"];
		string[] files = ["genshin/klee", "ff7"];

		Assert.Equal(["genshin/raiden"], TidyPlan.NewFolders(moves, folders.Contains, files.Contains));
		Assert.Equal(["ff7", "genshin/klee"], TidyPlan.InTheWay(moves, files.Contains));
	}

	[Fact]
	public void A_folder_whose_files_are_blocked_by_something_in_the_way_isnt_listed_as_removed_regression_the_summary_promised_to_remove_it()
	{
		var moves = new List<PlannedMove>
		{
			new(1, 1, "blocked/a.png", "genshin/klee"),
			new(2, 2, "partial/b.png", "genshin/raiden"),
			new(3, 3, "partial/c.png", "genshin/klee"),
			new(4, 4, "clear/d.png", "genshin/raiden"),
		};
		var disk = new Dictionary<string, IReadOnlyCollection<string>>
		{
			["blocked"] = ["a.png"],
			["partial"] = ["b.png", "c.png"],
			["clear"] = ["d.png"],
		};
		string[] files = ["genshin/klee"];

		Assert.Equal(["clear"], TidyPlan.LeftEmpty(moves, disk.GetValueOrDefault, _ => false, files.Contains));
	}
}
