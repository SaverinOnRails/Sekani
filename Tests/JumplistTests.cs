using Sekani.EditorCore;
using Range = Sekani.EditorCore.Range;

namespace Tests;

[TestClass]
public sealed class JumplistTests
{
	private static Jump At(int offset, string path = "a") => new(path, new SelectionSet([new Range(offset)]));

	private static int? Head(Jump? jump) => jump?.Selections[jump.Selections.PrimaryIndex].Head;

	private static Jump Shifted(Jump jump, params (int Start, int Delta)[] edits)
	{
		var list = new Jumplist();
		list.Save(jump);
		foreach (var (start, delta) in edits)
			list.ShiftForEdit("a", start, delta);
		return list.Back(At(9999, "other"))!;
	}

	[TestMethod]
	public void EmptyListHasNowhereToGo()
	{
		var list = new Jumplist();
		Assert.IsNull(list.Back(At(1)));
		Assert.IsNull(list.Next());
	}

	[TestMethod]
	public void BackAndNextWalkTheList()
	{
		var list = new Jumplist();
		list.Save(At(1));
		list.Save(At(2));

		Assert.AreEqual(2, Head(list.Back(At(3))));
		Assert.AreEqual(1, Head(list.Back(At(2))));
		Assert.IsNull(list.Back(At(1)));
		Assert.AreEqual(2, Head(list.Next()));
		Assert.AreEqual(3, Head(list.Next()));
		Assert.IsNull(list.Next());
	}

	[TestMethod]
	public void BackSkipsAnEntryAtTheCurrentPosition()
	{
		var list = new Jumplist();
		list.Save(At(1));
		list.Save(At(2));

		Assert.AreEqual(1, Head(list.Back(At(2))));
	}

	[TestMethod]
	public void SavingAfterGoingBackDropsForwardJumps()
	{
		var list = new Jumplist();
		list.Save(At(1));
		list.Save(At(2));
		list.Back(At(3));
		list.Back(At(2));
		list.Save(At(1));

		Assert.IsNull(list.Next());
		Assert.AreEqual(1, Head(list.Back(At(9))));
		Assert.IsNull(list.Back(At(1)));
	}

	[TestMethod]
	public void RepeatedJumpIsSavedOnce()
	{
		var list = new Jumplist();
		list.Save(At(1));
		list.Save(At(1));

		Assert.AreEqual(1, Head(list.Back(At(2))));
		Assert.IsNull(list.Back(At(1)));
	}

	[TestMethod]
	public void OldestJumpsAreDropped()
	{
		var list = new Jumplist();
		for (int i = 0; i < 150; i++) list.Save(At(i));

		int count = 0;
		while (list.Back(At(999)) is not null) count++;
		Assert.AreEqual(99, count);
	}

	[TestMethod]
	public void RestoresEveryCursorAndThePrimary()
	{
		var list = new Jumplist();
		list.Save(new Jump("a", new SelectionSet([new Range(1, 4), new Range(12, 9), new Range(20)], 1)));

		var selections = list.Back(At(50))!.Selections;
		Assert.AreEqual(3, selections.Count);
		Assert.AreEqual(1, selections.PrimaryIndex);
		Assert.AreEqual(12, selections[1].Anchor);
		Assert.AreEqual(9, selections[1].Head);
	}

	[TestMethod]
	[DataRow(100, 40, 540)]
	[DataRow(100, -40, 460)]
	[DataRow(800, 40, 500)]
	[DataRow(490, -30, 490)]
	[DataRow(500, 10, 510)]
	public void EditsShiftJumps(int start, int delta, int expected) =>
		Assert.AreEqual(expected, Head(Shifted(At(500), (start, delta))));

	[TestMethod]
	public void SeveralEditsShiftInOrder() =>
		Assert.AreEqual(503, Head(Shifted(At(500), (100, 1), (201, 1), (302, 1), (600, 1))));

	[TestMethod]
	public void CursorsMergeWhenTheirTextIsDeleted()
	{
		var jump = new Jump("a", new SelectionSet([new Range(10), new Range(20), new Range(40)], 2));

		var selections = Shifted(jump, (5, -20)).Selections;
		Assert.AreEqual(2, selections.Count);
		Assert.AreEqual(5, selections[0].Head);
		Assert.AreEqual(20, selections[selections.PrimaryIndex].Head);
	}

	[TestMethod]
	public void ClearKeepsThePlaceInTheList()
	{
		var list = new Jumplist();
		list.Save(At(1, "a"));
		list.Save(At(2, "b"));
		list.Save(At(3, "a"));
		list.Save(At(4, "b"));
		list.Save(At(5, "a"));
		list.Back(At(6, "b"));
		Assert.AreEqual(4, Head(list.Back(At(5, "a"))));

		list.Clear("a");

		Assert.AreEqual(6, Head(list.Next()));
		Assert.AreEqual(4, Head(list.Back(At(6, "b"))));
		Assert.AreEqual(2, Head(list.Back(At(4, "b"))));
		Assert.IsNull(list.Back(At(2, "b")));
	}

	[TestMethod]
	public void ClearAtTheEndStaysAtTheEnd()
	{
		var list = new Jumplist();
		list.Save(At(1, "b"));
		list.Save(At(2, "a"));

		list.Clear("a");

		Assert.IsNull(list.Next());
		Assert.AreEqual(1, Head(list.Back(At(3, "b"))));
		Assert.AreEqual(3, Head(list.Next()));
	}

	[TestMethod]
	public void ClearingTheOnlyFileEmptiesTheList()
	{
		var list = new Jumplist();
		list.Save(At(1));
		list.Save(At(2));

		list.Clear("a");

		Assert.IsNull(list.Next());
		Assert.IsNull(list.Back(At(3, "b")));
	}

	[TestMethod]
	public void BackSkipsDuplicatesLeftByClear()
	{
		var list = new Jumplist();
		list.Save(At(1, "b"));
		list.Save(At(2, "b"));
		list.Save(At(3, "a"));
		list.Save(At(2, "b"));

		list.Clear("a");

		Assert.AreEqual(1, Head(list.Back(At(2, "b"))));
	}

	[TestMethod]
	public void EditsInOneFileLeaveOtherFilesAlone() =>
		Assert.AreEqual(500, Head(Shifted(At(500, "b"), (0, 40))));
}
