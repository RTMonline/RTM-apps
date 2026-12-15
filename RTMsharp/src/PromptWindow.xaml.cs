using System.Windows;

namespace RTMsharp;

/// <summary>A small modal text-input dialog (used to rename a profile).</summary>
public partial class PromptWindow : Window
{
    public string Value => InputBox.Text;

    public PromptWindow(string title, string label, string initial)
    {
        InitializeComponent();
        Title = title;
        PromptLabel.Text = label;
        InputBox.Text = initial;
        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
