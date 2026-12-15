using keyvis;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace keyvis
{
    public partial class MainWindow : Window
    {
        private readonly GlobalKeyboardHook _hook;
        private readonly Dictionary<int, List<KeyViewModel>> _vkLookup = new();
        private KeyboardProfile _currentProfile;

        public MainWindow()
        {
            InitializeComponent();
            _currentProfile = KeyboardProfile.CreateDefault();
            ApplyProfile(_currentProfile);

            _hook = new GlobalKeyboardHook();
            _hook.KeyStateChanged += OnKeyStateChanged;
            Closed += (_, _) => _hook.Dispose();
        }

        private void ApplyProfile(KeyboardProfile profile)
        {
            _currentProfile = profile;
            _vkLookup.Clear();

            var viewRows = new List<List<KeyViewModel>>();
            foreach (var row in profile.Rows)
            {
                var vmRow = new List<KeyViewModel>();
                foreach (var keyDef in row)
                {
                    var vm = new KeyViewModel(keyDef);
                    vmRow.Add(vm);

                    if (!_vkLookup.TryGetValue(keyDef.VkCode, out var list))
                    {
                        list = new List<KeyViewModel>();
                        _vkLookup[keyDef.VkCode] = list;
                    }
                    list.Add(vm);
                }
                viewRows.Add(vmRow);
            }
            RowsControl.ItemsSource = viewRows;
        }

        private void OnKeyStateChanged(int vkCode, bool isPressed)
        {
            if (_vkLookup.TryGetValue(vkCode, out var keys))
            {
                foreach (var key in keys)
                    key.IsPressed = isPressed;
            }
        }

        private void Key_RightClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: KeyViewModel vm })
            {
                ShowKeyEditorDialog(vm);
            }
        }

        private void ShowKeyEditorDialog(KeyViewModel vm)
        {
            var dlg = new Window
            {
                Title = $"Customize Key (VK: 0x{vm.Model.VkCode:X2})",
                Width = 340,
                Height = 190,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Background,
                Foreground = Foreground
            };

            var root = new StackPanel { Margin = new Thickness(14) };
            root.Children.Add(new TextBlock { Text = "Key Label Text (or Unicode icon glyph):" });

            var textBox = new TextBox { Text = vm.Label, Margin = new Thickness(0, 4, 0, 10), Padding = new Thickness(4) };
            root.Children.Add(textBox);

            var iconRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var browseBtn = new Button { Content = "Choose Icon (.png/.ico)...", Padding = new Thickness(8, 3, 8, 3) };
            var clearBtn = new Button { Content = "Clear Icon", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(6, 0, 0, 0) };
            string? selectedIcon = vm.IconPath;

            browseBtn.Click += (_, _) =>
            {
                var ofd = new OpenFileDialog { Filter = "Image Files|*.png;*.ico;*.jpg;*.bmp" };
                if (ofd.ShowDialog() == true) selectedIcon = ofd.FileName;
            };
            clearBtn.Click += (_, _) => selectedIcon = null;

            iconRow.Children.Add(browseBtn);
            iconRow.Children.Add(clearBtn);
            root.Children.Add(iconRow);

            var okBtn = new Button { Content = "Apply", Width = 80, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(6, 4, 6, 4) };
            okBtn.Click += (_, _) =>
            {
                vm.Label = textBox.Text;
                vm.IconPath = selectedIcon;
                dlg.Close();
            };
            root.Children.Add(okBtn);

            dlg.Content = root;
            dlg.ShowDialog();
        }

        private void SaveProfile_Click(object sender, RoutedEventArgs e)
        {
            var sfd = new SaveFileDialog { Filter = "JSON Profile|*.json", FileName = "my-keyboard-profile.json" };
            if (sfd.ShowDialog() == true)
            {
                string json = JsonSerializer.Serialize(_currentProfile, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(sfd.FileName, json);
            }
        }

        private void LoadProfile_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog { Filter = "JSON Profile|*.json" };
            if (ofd.ShowDialog() == true)
            {
                string json = File.ReadAllText(ofd.FileName);
                var loaded = JsonSerializer.Deserialize<KeyboardProfile>(json);
                if (loaded != null) ApplyProfile(loaded);
            }
        }

        private void TopMost_Changed(object sender, RoutedEventArgs e) =>
            Topmost = TopMostCheck.IsChecked == true;
    }
}