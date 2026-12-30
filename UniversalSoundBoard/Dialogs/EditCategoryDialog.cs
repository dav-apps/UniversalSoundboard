using System.Collections.Generic;
using UniversalSoundboard.Common;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Models;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace UniversalSoundboard.Dialogs
{
    public class EditCategoryDialog : Dialog
    {
        private TextBox EditCategoryTextBox;
        private ComboBox IconSelectionComboBox;

        public string Name
        {
            get => EditCategoryTextBox.Text;
        }
        public string Icon
        {
            get => (string)IconSelectionComboBox.SelectedItem;
        }

        public EditCategoryDialog(Category category)
            : base(
                  FileManager.loader.GetString("EditCategoryDialog-Title"),
                  FileManager.loader.GetString("Actions-Save"),
                  FileManager.loader.GetString("Actions-Cancel")
            )
        {
            Content = GetContent(category);
        }

        private StackPanel GetContent(Category category)
        {
            StackPanel stackPanel = new StackPanel
            {
                Orientation = Orientation.Vertical
            };

            EditCategoryTextBox = new TextBox
            {
                Text = category.Name,
                PlaceholderText = FileManager.loader.GetString("NewCategoryDialog-NewCategoryTextBoxPlaceholder"),
                Width = 300
            };
            EditCategoryTextBox.TextChanged += EditCategoryTextBox_TextChanged;

            List<string> IconsList = FileManager.GetIconsList();
            if (!IconsList.Contains(category.Icon)) IconsList.Add(category.Icon);
            IconSelectionComboBox = new ComboBox
            {
                ItemsSource = IconsList,
                ItemTemplate = (DataTemplate)Application.Current.Resources["CategoryPickerIconTemplate"],
                Margin = new Thickness(0, 15, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };

            IconSelectionComboBox.SelectedItem = category.Icon;

            stackPanel.Children.Add(EditCategoryTextBox);
            stackPanel.Children.Add(IconSelectionComboBox);

            return stackPanel;
        }

        private void EditCategoryTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ContentDialog.IsPrimaryButtonEnabled = EditCategoryTextBox.Text.Length >= 2;
        }
    }
}
