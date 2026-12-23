using Sekani.EditorCore.Config;

namespace Sekani.EditorCore;

public interface IThemeManager
{
	public void LoadTheme(Theme theme, Theme? defaultTheme);
}
