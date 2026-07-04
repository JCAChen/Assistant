using System.Windows.Controls;
using EcomAssistant.ViewModels;

namespace EcomAssistant.Views;

public partial class OrderPanel : UserControl
{
    public OrderPanel()
    {
        InitializeComponent();
    }
    
    /// <summary>
    /// 打开日志查看器窗口
    /// </summary>
    private void BtnOpenLogViewer_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        var logViewer = LogViewerWindow.GetInstance();
        if (!logViewer.IsVisible)
        {
            logViewer.Show();
        }
        else
        {
            logViewer.Activate();
        }
    }
}
