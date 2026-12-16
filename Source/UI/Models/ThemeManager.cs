using Sekani.EditorCore;
using Sekani.EditorCore.Config;
namespace SekaniUI.Models;

public sealed class ThemeManager : IThemeManager
{
	private Theme _activeTheme = null;

	public void LoadTheme(Theme theme)
	{
		_activeTheme = theme;
	}
}
