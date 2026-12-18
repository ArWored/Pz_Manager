using System.Windows;

namespace Pz_Manager
{
    public partial class SortWindow : Window
    {
        public string SelectedMode { get; private set; } = "name";
        public bool EnabledFirst { get; private set; } = true;

        public SortWindow(string currentMode, bool enabledFirst)
        {
            InitializeComponent();

            ChkEnabledFirst.IsChecked = enabledFirst;

            if (currentMode == "category")
                RbCategory.IsChecked = true;
            else if (currentMode == "build")
                RbBuild.IsChecked = true;
            else if (currentMode == "deps")
                RbDeps.IsChecked = true;
            else
                RbName.IsChecked = true;
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (RbCategory.IsChecked == true)
                SelectedMode = "category";
            else if (RbBuild.IsChecked == true)
                SelectedMode = "build";
            else if (RbDeps.IsChecked == true)
                SelectedMode = "deps";
            else
                SelectedMode = "name";

            EnabledFirst = ChkEnabledFirst.IsChecked == true;
            DialogResult = true;
            Close();
        }
    }
}
