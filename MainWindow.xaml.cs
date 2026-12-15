using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace keyvis
{
    public partial class MainWindow : Window
    {
        private readonly GlobalKeyboardHook _hook;
        private readonly AppSettingsStore _settingsStore;
        private readonly AppSettings _settings;
        private readonly Dictionary<int, List<KeyViewModel>> _vkLookup = new();
        private ObservableCollection<ObservableCollection<KeyViewModel>> _viewRows = new();
        private KeyViewModel? _selectedKey;
        private string? _currentProfilePath;
        private string _currentProfileName = "Default 75% ANSI";
        private bool _isLayoutDirty;
        private bool _suppressEditorEvents;
        private bool _isCapturingVk;

        public MainWindow() : this(Array.Empty<string>())
        {
        }

        public MainWindow(string[] startupArgs)
        {
            InitializeComponent();
            _settingsStore = new AppSettingsStore();
            _settings = _settingsStore.Load();

            var startup = _settingsStore.ResolveStartupProfile(startupArgs);
            ApplyProfile(startup.Profile, startup.SourcePath);
            ResetDefaultMenuItem.IsEnabled = startup.CanResetDefault;
            if (!string.IsNullOrWhiteSpace(startup.StatusMessage))
                StatusHint.Text = startup.StatusMessage;

            _hook = new GlobalKeyboardHook();
            _hook.KeyStateChanged += OnKeyStateChanged;
            Closed += (_, _) => _hook.Dispose();
        }

        private void ApplyProfile(KeyboardProfile profile, string? sourcePath = null)
        {
            _selectedKey = null;
            _currentProfilePath = sourcePath;
            _currentProfileName = string.IsNullOrWhiteSpace(profile.ProfileName)
                ? "Custom Profile"
                : profile.ProfileName;

            _viewRows = new ObservableCollection<ObservableCollection<KeyViewModel>>();

            foreach (var row in profile.Rows)
            {
                var vmRow = new ObservableCollection<KeyViewModel>();
                foreach (var keyDef in row)
                {
                    var vm = new KeyViewModel(keyDef) { IsEditMode = EditModeCheck.IsChecked == true };
                    AttachKeyTracking(vm);
                    vmRow.Add(vm);
                }
                vmRow.CollectionChanged += (_, _) => _isLayoutDirty = true;
                _viewRows.Add(vmRow);
            }

            _viewRows.CollectionChanged += (_, _) => _isLayoutDirty = true;
            _isLayoutDirty = false;

            RowsControl.ItemsSource = _viewRows;
            RebuildVkLookup();

            if (_viewRows.Count > 0 && _viewRows[0].Count > 0)
                SelectKey(_viewRows[0][0]);
        }

        private void AttachKeyTracking(KeyViewModel vm)
        {
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(KeyViewModel.Label)
                    or nameof(KeyViewModel.WidthU)
                    or nameof(KeyViewModel.VkCode)
                    or nameof(KeyViewModel.IsSpacer)
                    or nameof(KeyViewModel.IconPath))
                {
                    _isLayoutDirty = true;
                }
            };
        }

        private void RebuildVkLookup()
        {
            _vkLookup.Clear();
            foreach (var row in _viewRows)
            {
                foreach (var vm in row)
                {
                    if (vm.IsSpacer || vm.VkCode <= 0) continue;
                    if (!_vkLookup.TryGetValue(vm.VkCode, out var list))
                    {
                        list = new List<KeyViewModel>();
                        _vkLookup[vm.VkCode] = list;
                    }
                    list.Add(vm);
                }
            }
        }

        private KeyboardProfile BuildProfileFromView() => new()
        {
            ProfileName = _currentProfileName,
            Rows = _viewRows.Select(r => r.Select(vm => vm.Model).ToList()).ToList()
        };

        private void OnKeyStateChanged(int vkCode, bool isPressed)
        {
            if (_isCapturingVk && isPressed && _selectedKey != null)
            {
                _isCapturingVk = false;
                CaptureVkBtn.Content = "Capture Key";
                _selectedKey.VkCode = vkCode;
                _suppressEditorEvents = true;
                EditVkBox.Text = $"{vkCode:X2}";
                _suppressEditorEvents = false;
                RebuildVkLookup();
                return;
            }

            if (_vkLookup.TryGetValue(vkCode, out var keys))
            {
                foreach (var key in keys)
                    key.IsPressed = isPressed;
            }
        }

        private void EditMode_Changed(object sender, RoutedEventArgs e)
        {
            bool editing = EditModeCheck.IsChecked == true;
            EditorPanel.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            StatusHint.Text = editing ? "Click any keycap below to edit" : "Press any keys to visualize";
            _isCapturingVk = false;
            CaptureVkBtn.Content = "Capture Key";

            foreach (var row in _viewRows)
                foreach (var vm in row)
                    vm.IsEditMode = editing;

            if (!editing && _selectedKey != null)
            {
                _selectedKey.IsSelected = false;
                _selectedKey = null;
            }
            else if (editing && _selectedKey == null && _viewRows.Count > 0 && _viewRows[0].Count > 0)
            {
                SelectKey(_viewRows[0][0]);
            }
        }

        private void Key_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (EditModeCheck.IsChecked != true) return;
            if (sender is FrameworkElement { DataContext: KeyViewModel vm })
            {
                SelectKey(vm);
                e.Handled = true;
            }
        }

        private void SelectKey(KeyViewModel vm)
        {
            if (_selectedKey != null) _selectedKey.IsSelected = false;
            _selectedKey = vm;
            _selectedKey.IsSelected = EditModeCheck.IsChecked == true;

            _suppressEditorEvents = true;
            EditLabelBox.Text = vm.Label;
            EditWidthBox.Text = vm.WidthU.ToString("0.##", CultureInfo.InvariantCulture);
            EditVkBox.Text = $"{vm.VkCode:X2}";
            EditSpacerCheck.IsChecked = vm.IsSpacer;
            _suppressEditorEvents = false;
        }

        private void EditLabelBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressEditorEvents || _selectedKey == null) return;
            _selectedKey.Label = EditLabelBox.Text;
        }

        private void WidthMinus_Click(object sender, RoutedEventArgs e) => AdjustWidth(-0.25);
        private void WidthPlus_Click(object sender, RoutedEventArgs e) => AdjustWidth(0.25);

        private void AdjustWidth(double delta)
        {
            if (_selectedKey == null) return;
            _selectedKey.WidthU += delta;
            EditWidthBox.Text = _selectedKey.WidthU.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void EditWidthBox_Commit(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null) return;
            if (double.TryParse(EditWidthBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double w))
            {
                _selectedKey.WidthU = w;
                EditWidthBox.Text = _selectedKey.WidthU.ToString("0.##", CultureInfo.InvariantCulture);
            }
        }

        private void EditWidthBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) EditWidthBox_Commit(sender, e);
        }

        private void EditVkBox_Commit(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null) return;
            string hex = EditVkBox.Text.Replace("0x", "", StringComparison.OrdinalIgnoreCase).Trim();
            if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int vk))
            {
                _selectedKey.VkCode = vk;
                EditVkBox.Text = $"{vk:X2}";
                RebuildVkLookup();
            }
        }

        private void EditVkBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) EditVkBox_Commit(sender, e);
        }

        private void CaptureVkBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null) return;
            _isCapturingVk = !_isCapturingVk;
            CaptureVkBtn.Content = _isCapturingVk ? "Press a key..." : "Capture Key";
        }

        private void EditSpacer_Changed(object sender, RoutedEventArgs e)
        {
            if (_suppressEditorEvents || _selectedKey == null) return;
            _selectedKey.IsSpacer = EditSpacerCheck.IsChecked == true;
            RebuildVkLookup();
        }

        private void ChooseIcon_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null) return;
            var ofd = new OpenFileDialog { Filter = "Image Files|*.png;*.ico;*.jpg;*.bmp" };
            if (ofd.ShowDialog() == true) _selectedKey.IconPath = ofd.FileName;
        }

        private void ClearIcon_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey != null) _selectedKey.IconPath = null;
        }

        private (ObservableCollection<KeyViewModel>? row, int index) FindSelectedLocation()
        {
            if (_selectedKey == null) return (null, -1);
            foreach (var row in _viewRows)
            {
                int idx = row.IndexOf(_selectedKey);
                if (idx >= 0) return (row, idx);
            }
            return (null, -1);
        }

        private void MoveKeyLeft_Click(object sender, RoutedEventArgs e)
        {
            var (row, idx) = FindSelectedLocation();
            if (row != null && idx > 0) row.Move(idx, idx - 1);
        }

        private void MoveKeyRight_Click(object sender, RoutedEventArgs e)
        {
            var (row, idx) = FindSelectedLocation();
            if (row != null && idx >= 0 && idx < row.Count - 1) row.Move(idx, idx + 1);
        }

        private void AddKey_Click(object sender, RoutedEventArgs e)
        {
            var (row, idx) = FindSelectedLocation();
            row ??= _viewRows.LastOrDefault();
            if (row == null) return;

            var newKey = new KeyViewModel(new KeyDefinition { VkCode = 0x41, Label = "New", WidthU = 1.0 })
            {
                IsEditMode = true
            };
            AttachKeyTracking(newKey);
            row.Insert(idx >= 0 ? idx + 1 : row.Count, newKey);
            RebuildVkLookup();
            SelectKey(newKey);
        }

        private void DeleteKey_Click(object sender, RoutedEventArgs e)
        {
            var (row, idx) = FindSelectedLocation();
            if (row == null || idx < 0) return;

            row.RemoveAt(idx);
            RebuildVkLookup();
            if (row.Count > 0) SelectKey(row[Math.Min(idx, row.Count - 1)]);
            else _selectedKey = null;
        }

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            var newKey = new KeyViewModel(new KeyDefinition { VkCode = 0x41, Label = "Key", WidthU = 1.0 })
            {
                IsEditMode = true
            };
            AttachKeyTracking(newKey);
            var newRow = new ObservableCollection<KeyViewModel> { newKey };
            newRow.CollectionChanged += (_, _) => _isLayoutDirty = true;
            _viewRows.Add(newRow);
            RebuildVkLookup();
            SelectKey(newKey);
        }

        private void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            var (row, _) = FindSelectedLocation();
            if (row == null || _viewRows.Count <= 1) return;

            _viewRows.Remove(row);
            RebuildVkLookup();
            var next = _viewRows.Last().FirstOrDefault();
            if (next != null) SelectKey(next);
        }

        private void SaveProfile_Click(object sender, RoutedEventArgs e)
        {
            var sfd = new SaveFileDialog
            {
                Filter = "JSON Profile|*.json",
                FileName = "my-keyboard-profile.json",
                InitialDirectory = _settingsStore.PortableDirectory
            };
            if (sfd.ShowDialog() != true) return;

            try
            {
                string fileName = Path.GetFileNameWithoutExtension(sfd.FileName);
                if (!string.IsNullOrWhiteSpace(fileName)
                    && _currentProfileName is "Default 75% ANSI" or "Custom Profile")
                {
                    _currentProfileName = fileName;
                }

                BuildProfileFromView().SaveToFile(sfd.FileName);
                _currentProfilePath = sfd.FileName;
                _isLayoutDirty = false;
                StatusHint.Text = $"Saved: {Path.GetFileName(sfd.FileName)}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"Failed to save profile: {ex.Message}", "Save Profile",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadProfile_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Filter = "JSON Profile|*.json",
                InitialDirectory = _settingsStore.PortableDirectory
            };
            if (ofd.ShowDialog() != true) return;

            var (loaded, error) = KeyboardProfile.LoadFromFile(ofd.FileName);
            if (loaded == null)
            {
                MessageBox.Show(this, error ?? "Failed to load profile.", "Load Profile",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ApplyProfile(loaded, ofd.FileName);
            StatusHint.Text = $"Loaded: {Path.GetFileName(ofd.FileName)}";
        }

        private void SetDefault_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string? existingPath = !_isLayoutDirty ? _currentProfilePath : null;
                var (resolvedPath, statusMessage) = _settingsStore.SetDefaultProfile(
                    _settings,
                    BuildProfileFromView(),
                    existingPath);

                _currentProfilePath = resolvedPath;
                _isLayoutDirty = false;
                ResetDefaultMenuItem.IsEnabled = true;
                StatusHint.Text = statusMessage;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"Failed to set default profile: {ex.Message}", "Set Default",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ResetDefault_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _settingsStore.ResetDefault(_settings);
                ApplyProfile(KeyboardProfile.CreateDefault(), null);
                ResetDefaultMenuItem.IsEnabled = false;
                StatusHint.Text = "Default reset to built-in 75% ANSI";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"Failed to reset default profile: {ex.Message}", "Reset Default",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void MenuBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { ContextMenu: { } menu } btn)
            {
                menu.PlacementTarget = btn;
                menu.Placement = PlacementMode.Bottom;
                menu.IsOpen = true;
            }
        }

        private void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
                e.Handled = true;
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (EditModeCheck.IsChecked == true) return;
            if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState.Minimized;

        private void Close_Click(object sender, RoutedEventArgs e) =>
            Close();

        private void TopMost_Changed(object sender, RoutedEventArgs e) =>
            Topmost = TopMostMenuItem.IsChecked;
    }
}