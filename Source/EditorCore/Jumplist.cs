using System.Reflection.Metadata;

namespace Sekani.EditorCore;

public sealed class Jumplist
{
	public void Save()
	{
		Console.WriteLine("Writing to jumplist");
	}

	public void Next() { }

	public void Back() { }
}
