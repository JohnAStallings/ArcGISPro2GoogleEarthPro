using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace ArcGISPro2GoogleEarthPro
{
    /// <summary>
    /// The About window: how to use the tool, in sections that open and close, plus the Kyper GIS details.
    /// The find box shows and opens only the sections that mention what is typed.
    /// </summary>
    public partial class AboutWindow : Window
    {
        // Each section's text, lower case, read once on the first search
        private Dictionary<Expander, string> _sectionText = null;

        public AboutWindow()
        {
            InitializeComponent();
            VersionText.Text = "Version " + typeof(AboutWindow).Assembly.GetName().Version.ToString(2);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void Website_Click(object sender, RoutedEventArgs e) => WebLink.Open(WebLink.KyperWebsite);

        private void Email_Click(object sender, RoutedEventArgs e) => WebLink.Open(WebLink.KyperEmail);

        private IEnumerable<Expander> Sections => Root.Children.OfType<Expander>();

        private void ExpandAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (Expander x in Sections.Where(x => x.Visibility == Visibility.Visible)) { x.IsExpanded = true; }
        }

        private void CollapseAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (Expander x in Sections) { x.IsExpanded = false; }
        }

        private void FindBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            FindHint.Visibility = FindBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _sectionText ??= Sections.ToDictionary(x => x, x => SectionText(x).ToLowerInvariant());

            string[] words = FindBox.Text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int shown = 0;
            foreach (Expander x in Sections)
            {
                bool match = words.All(w => _sectionText[x].Contains(w));
                x.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (words.Length > 0) x.IsExpanded = match;
                if (match) shown++;
            }

            // A group heading shows while any section under it does
            Style group = (Style)FindResource("Group");
            TextBlock heading = null;
            foreach (UIElement child in Root.Children)
            {
                if (child is TextBlock text && text.Style == group)
                {
                    heading = text;
                    heading.Visibility = Visibility.Collapsed;
                }
                else if (child is Expander && child.Visibility == Visibility.Visible && heading != null)
                {
                    heading.Visibility = Visibility.Visible;
                }
            }
            FindNone.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>All the words in a section: its header, paragraphs and sketch labels.</summary>
        private static string SectionText(Expander section)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(section.Header).Append(' ');
            Collect(section.Content as DependencyObject, sb);
            return sb.ToString();
        }

        private static void Collect(DependencyObject node, StringBuilder sb)
        {
            if (node == null) return;
            // TextBlock.Text leaves out bold and other formatted text, so read the whole range
            if (node is TextBlock text) { sb.Append(new TextRange(text.ContentStart, text.ContentEnd).Text).Append(' '); return; }
            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d) Collect(d, sb);
            }
        }
    }
}
