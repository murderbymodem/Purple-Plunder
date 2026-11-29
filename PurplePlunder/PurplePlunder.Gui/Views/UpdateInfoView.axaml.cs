using Avalonia.Controls;
using PurplePlunder.Shared.Reflection;

namespace PurplePlunder.Gui.Views
{
    public partial class UpdateInfoView : Window
    {
        public UpdateInfoView()
        {
            // Without this the window opens empty: its content is defined in UpdateInfoView.axaml
            InitializeComponent();

            Title = AssemblyUtil.Get.GetProductName() + " - Update Available";
        }
    }
}