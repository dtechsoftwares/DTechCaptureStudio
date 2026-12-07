using System.Windows.Controls;
using System.Windows.Input;
using DTechCaptureStudio.App.ViewModels;

namespace DTechCaptureStudio.App.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is LibraryViewModel vm && vm.PlayCommand.CanExecute(null))
        {
            vm.PlayCommand.Execute(null);
        }
    }
}
