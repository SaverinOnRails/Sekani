namespace Sekani.EditorCore;

public sealed record Jump(string Path, SelectionSet Selections)
{
	public bool IsSameAs(Jump other) =>
		Path == other.Path
		&& Selections.PrimaryIndex == other.Selections.PrimaryIndex
		&& Selections.Ranges.SequenceEqual(other.Selections.Ranges);
}

public sealed class Jumplist
{
	private const int MaxJumps = 100;
	private readonly List<Jump> _jumps = [];
	private int _index;

	public void Save(Jump jump)
	{
		if (_index < _jumps.Count)
			_jumps.RemoveRange(_index + 1, _jumps.Count - _index - 1);
		if (_jumps.Count == 0 || !_jumps[^1].IsSameAs(jump))
			_jumps.Add(jump);
		if (_jumps.Count > MaxJumps)
			_jumps.RemoveAt(0);
		_index = _jumps.Count;
	}

	public Jump? Back(Jump current)
	{
		if (_index == _jumps.Count)
		{
			Save(current);
			_index--;
		}
		while (_index > 0)
		{
			var jump = _jumps[--_index];
			if (!jump.IsSameAs(current)) return jump;
		}
		return null;
	}

	public Jump? Next() => _index + 1 < _jumps.Count ? _jumps[++_index] : null;

	public void ShiftForEdit(string path, int start, int delta)
	{
		int Shift(int offset) => offset >= start ? Math.Max(start, offset + delta) : offset;

		for (int i = 0; i < _jumps.Count; i++)
		{
			var jump = _jumps[i];
			if (jump.Path != path) continue;
			_jumps[i] = jump with { Selections = jump.Selections.MapOffsets(Shift) };
		}
	}

	public void Clear(string path)
	{
		_index -= _jumps.Take(_index).Count(j => j.Path == path);
		_jumps.RemoveAll(j => j.Path == path);
	}
}
