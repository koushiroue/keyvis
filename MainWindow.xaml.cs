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
        private KeyViewModel? _selectedKey;
        private bool _isCapturingVk;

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
            var selectedModel = _selectedKey?.Model;
            _selectedKey = null;
            _currentProfile = profile;
            _vkLookup.Clear();

            var viewRows = new List<List<KeyViewModel>>();
            foreach (var row in profile.Rows)
            {
                var vmRow = new List<KeyViewModel>();
                foreach (var keyDef in row)
                {
                    var vm = new KeyViewModel(keyDef);
                    if (ReferenceEquals(keyDef, selectedModel))
                    {
                        _selectedKey = vm;
                        vm.IsSelected = EditModeCheck.IsChecked == true;
                    }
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
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnKeyStateChanged(vkCode, isPressed)));
                return;
            }

            if (_isCapturingVk && isPressed && _selectedKey != null)
            {
                _isCapturingVk = false;
                CaptureVkBtn.Content = "Capture Key";
                UpdateKeyVk(_selectedKey, vkCode);
                EditVkBox.Text = vkCode.ToString("X2");
                StatusHint.Text = $"Captured VK: 0x{vkCode:X2}";
            }

            if (_vkLookup.TryGetValue(vkCode, out var keys))
            {
                foreach (var key in keys)
                    key.IsPressed = isPressed;
            }
        }

        private void Key_LeftClick(object sender, MouseButtonEventArgs e)
        {
            if (EditModeCheck.IsChecked != true || sender is not FrameworkElement { DataContext: KeyViewModel vm })
                return;

            SelectKey(vm);
            EditLabelBox.Text = vm.Label;
            EditWidthBox.Text = vm.Model.WidthU.ToString("0.###");
            EditVkBox.Text = vm.Model.VkCode.ToString("X2");
            EditSpacerCheck.IsChecked = string.IsNullOrEmpty(vm.Label);
            StatusHint.Text = $"Selected {vm.Label} (VK: 0x{vm.Model.VkCode:X2})";
            e.Handled = true;
        }

        private void Key_RightClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: KeyViewModel vm })
            {
                SelectKey(vm);
                EditLabelBox.Text = vm.Label;
                EditWidthBox.Text = vm.Model.WidthU.ToString("0.###");
                EditVkBox.Text = vm.Model.VkCode.ToString("X2");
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

        private void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void KeyboardLayout_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (EditModeCheck.IsChecked != true && e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void MenuBtn_Click(object sender, RoutedEventArgs e)
        {
            MenuBtn.ContextMenu.PlacementTarget = MenuBtn;
            MenuBtn.ContextMenu.IsOpen = true;
        }

        private void SetDefault_Click(object sender, RoutedEventArgs e)
        {
            var json = JsonSerializer.Serialize(_currentProfile, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText("default-profile.json", json);
        }

        private void ResetDefault_Click(object sender, RoutedEventArgs e)
        {
            ApplyProfile(KeyboardProfile.CreateDefault());
            if (File.Exists("default-profile.json"))
                File.Delete("default-profile.json");
        }

        private void EditMode_Changed(object sender, RoutedEventArgs e)
        {
            bool editing = EditModeCheck.IsChecked == true;
            if (_selectedKey != null)
                _selectedKey.IsSelected = editing;
            EditorPanel.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            StatusHint.Text = editing ? "Click a key to select it for editing" : "Press any keys to visualize";
        }

        private void SelectKey(KeyViewModel vm)
        {
            if (_selectedKey != null)
                _selectedKey.IsSelected = false;

            _selectedKey = vm;
            vm.IsSelected = EditModeCheck.IsChecked == true;
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void EditLabelBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_selectedKey != null)
                _selectedKey.Label = EditLabelBox.Text;
        }

        private void WidthMinus_Click(object sender, RoutedEventArgs e) => ChangeSelectedWidth(-0.25);
        private void WidthPlus_Click(object sender, RoutedEventArgs e) => ChangeSelectedWidth(0.25);

        private void ChangeSelectedWidth(double delta)
        {
            if (_selectedKey == null)
                return;

            var width = Math.Max(0.25, _selectedKey.Model.WidthU + delta);
            _selectedKey.Model.WidthU = width;
            _selectedKey.OnPropertyChanged(nameof(KeyViewModel.PixelWidth));
            EditWidthBox.Text = width.ToString("0.###");
        }

        private void EditWidthBox_Commit(object sender, RoutedEventArgs e) => CommitWidth();

        private void EditWidthBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitWidth();
                EditWidthBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }
        }

        private void CommitWidth()
        {
            if (_selectedKey != null && double.TryParse(EditWidthBox.Text, out var width))
            {
                _selectedKey.Model.WidthU = Math.Max(0.25, width);
                _selectedKey.OnPropertyChanged(nameof(KeyViewModel.PixelWidth));
                EditWidthBox.Text = _selectedKey.Model.WidthU.ToString("0.###");
            }
        }

        private void EditVkBox_Commit(object sender, RoutedEventArgs e) => CommitVk();

        private void EditVkBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitVk();
                EditVkBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }
        }

        private void CommitVk()
        {
            if (_selectedKey != null && int.TryParse(EditVkBox.Text, System.Globalization.NumberStyles.HexNumber, null, out var vk))
                UpdateKeyVk(_selectedKey, vk);
        }

        private void UpdateKeyVk(KeyViewModel key, int vkCode)
        {
            int previousVk = key.Model.VkCode;
            if (_vkLookup.TryGetValue(previousVk, out var previousKeys))
            {
                previousKeys.Remove(key);
                if (previousKeys.Count == 0)
                    _vkLookup.Remove(previousVk);
            }

            key.Model.VkCode = vkCode;
            if (!_vkLookup.TryGetValue(vkCode, out var keys))
            {
                keys = new List<KeyViewModel>();
                _vkLookup[vkCode] = keys;
            }

            if (!keys.Contains(key))
                keys.Add(key);
        }

        private void CaptureVkBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_isCapturingVk)
            {
                _isCapturingVk = false;
                CaptureVkBtn.Content = "Capture Key";
                StatusHint.Text = "Key capture cancelled";
                return;
            }

            if (_selectedKey == null)
            {
                StatusHint.Text = "Select a key before capturing a keycode";
                return;
            }

            _isCapturingVk = true;
            CaptureVkBtn.Content = "Press a key...";
            StatusHint.Text = "Press the key to assign to the selected key";
        }

        private void EditSpacer_Changed(object sender, RoutedEventArgs e)
        {
            if (_selectedKey != null)
                _selectedKey.Model.Label = EditSpacerCheck.IsChecked == true ? "" : _selectedKey.Model.Label;
        }

        private void ChooseIcon_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null)
                return;

            var ofd = new OpenFileDialog { Filter = "Image Files|*.png;*.ico;*.jpg;*.bmp" };
            if (ofd.ShowDialog() == true)
                _selectedKey.IconPath = ofd.FileName;
        }

        private void ClearIcon_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey != null)
                _selectedKey.IconPath = null;
        }

        private void MoveKeyLeft_Click(object sender, RoutedEventArgs e) => MoveSelectedKey(-1);
        private void MoveKeyRight_Click(object sender, RoutedEventArgs e) => MoveSelectedKey(1);

        private void MoveSelectedKey(int offset)
        {
            if (_selectedKey == null)
                return;

            foreach (var row in _currentProfile.Rows)
            {
                var index = row.IndexOf(_selectedKey.Model);
                if (index < 0)
                    continue;

                var target = index + offset;
                if (target >= 0 && target < row.Count)
                {
                    row.RemoveAt(index);
                    row.Insert(target, _selectedKey.Model);
                    ApplyProfile(_currentProfile);
                }
                break;
            }
        }

        private void AddKey_Click(object sender, RoutedEventArgs e)
        {
            var row = _selectedKey == null
                ? null
                : _currentProfile.Rows.FirstOrDefault(r => r.Contains(_selectedKey.Model));
            row ??= _currentProfile.Rows.FirstOrDefault();

            if (row == null)
                return;

            row.Add(new KeyDefinition { Label = "Key", VkCode = 0 });
            ApplyProfile(_currentProfile);
        }

        private void DeleteKey_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null)
                return;

            foreach (var row in _currentProfile.Rows)
            {
                if (row.Remove(_selectedKey.Model))
                {
                    _selectedKey = null;
                    ApplyProfile(_currentProfile);
                    break;
                }
            }
        }

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            _currentProfile.Rows.Add(new List<KeyDefinition>());
            ApplyProfile(_currentProfile);
        }

        private void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey != null)
            {
                var row = _currentProfile.Rows.FirstOrDefault(r => r.Contains(_selectedKey.Model));
                if (row != null)
                {
                    _currentProfile.Rows.Remove(row);
                    _selectedKey = null;
                    ApplyProfile(_currentProfile);
                }
            }
        }

        private void TopMost_Changed(object sender, RoutedEventArgs e) =>
            Topmost = TopMostMenuItem.IsChecked;
    }
}