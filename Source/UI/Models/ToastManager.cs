using Sekani.EditorCore;
using Avalonia.Threading;
using ShadUI;

namespace SekaniUI.Models;

public sealed class ToastManager : IToastManager
{
	private ShadUI.ToastManager _toastManager;
	private double _delayS = 3.5;

	public ToastManager(ShadUI.ToastManager toastManager)
	{
		_toastManager = toastManager;
	}

	//Toasts can be invoked from any thread other than the UI thread
	public void ShowErrorToast(string header, string message)
	{
		Dispatcher.UIThread.Post(() =>
		{
			_toastManager.CreateToast(header).WithContent(message).WithDelay(_delayS).OnTopRight().ShowError();
		});
	}

	public void ShowSimpleToast(string message)
	{
		Dispatcher.UIThread.Post(() =>
		{
			_toastManager.CreateToast(message).WithDelay(_delayS).OnTopRight().Show();
		});
	}

	public void ShowSuccessToast(string header, string message)
	{
		Dispatcher.UIThread.Post(() =>
		{
			_toastManager.CreateToast(header).WithContent(message).WithDelay(_delayS).OnTopRight().ShowSuccess();
		});
	}

	public void ShowWarningToast(string header, string message)
	{
		Dispatcher.UIThread.Post(() =>
		{
			_toastManager.CreateToast(header).WithContent(message).WithDelay(_delayS).OnTopRight().ShowWarning();
		});
	}
}
