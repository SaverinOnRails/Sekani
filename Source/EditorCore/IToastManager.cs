namespace Sekani.EditorCore;

public interface IToastManager
{
	public void ShowSimpleToast(string message);

	public void ShowErrorToast(string header, string message);

	public void ShowWarningToast(string header, string message);

	public void ShowSuccessToast(string header, string message);
}
