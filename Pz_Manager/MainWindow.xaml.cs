using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Pz_Manager
{
    public partial class MainWindow : Window
    {
        private List<ModItem> _allMods = new List<ModItem>();
        private List<PresetData> _presets = new List<PresetData>();
        private string _lastSortMode = "name";
        private bool _lastEnabledFirst = true;

        public MainWindow()
        {
            InitializeComponent();
            TxtWorkshopPath.Text = ModService.FindSteamWorkshopPath();
            TxtZomboidPath.Text = ModService.FindZomboidPath();
            LoadMods();
            LoadPresetsUi();
        }

        private void LoadMods()
        {
            _allMods = ModService.LoadAllMods(TxtWorkshopPath.Text, TxtZomboidPath.Text);
            RefreshModList();
            UpdateStatus("");
        }

        private void RefreshModList()
        {
            if (LstMods == null) return;

            var selected = LstMods.SelectedItem as ModItem;
            var search = (TxtSearch.Text ?? "").Trim().ToLower();
            int filter = CmbFilter.SelectedIndex;
            var filtered = new List<ModItem>();

            foreach (var m in _allMods)
            {
                if (filter == 1 && !m.IsEnabled) continue;
                if (filter == 2 && m.IsEnabled) continue;
                if (search.Length > 0 && !(m.Name.ToLower().Contains(search) || m.Id.ToLower().Contains(search)
                    || m.Category.ToLower().Contains(search) || m.BuildVersion.ToLower().Contains(search) || m.WorkshopId.Contains(search)))
                    continue;
                filtered.Add(m);
            }

            LstMods.ItemsSource = filtered;
            if (selected != null) LstMods.SelectedItem = selected;
        }

        private void UpdateStatus(string msg)
        {
            var info = "Всего модов: " + _allMods.Count + " | Включено: " + _allMods.Count(m => m.IsEnabled);
            TxtStatus.Text = string.IsNullOrEmpty(msg) ? info : info + "   —   " + msg;
        }

        private void BtnBrowseWorkshop_Click(object sender, RoutedEventArgs e)
        {
            var folder = PickFolder(TxtWorkshopPath.Text, "Выберите папку Steam Workshop (108600)");
            if (folder != null) { TxtWorkshopPath.Text = folder; LoadMods(); }
        }

        private void BtnBrowseZomboid_Click(object sender, RoutedEventArgs e)
        {
            var folder = PickFolder(TxtZomboidPath.Text, "Выберите папку Zomboid");
            if (folder != null) { TxtZomboidPath.Text = folder; LoadMods(); LoadPresetsUi(); }
        }

        private string PickFolder(string initialPath, string desc)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = desc })
            {
                if (Directory.Exists(initialPath)) dlg.SelectedPath = initialPath;
                return dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dlg.SelectedPath : null;
            }
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadMods();
            LoadPresetsUi();
            UpdateStatus("Обновлено.");
        }

        private void BtnSaveToGame_Click(object sender, RoutedEventArgs e)
        {
            if (ModService.IsGameRunning())
            {
                var ans = MessageBox.Show("Project Zomboid сейчас запущен! Изменения сработают при следующем запуске.\n\nСохранить сейчас?",
                    "Игра запущена", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (ans != MessageBoxResult.Yes) return;
            }

            var enabled = _allMods.Where(m => m.IsEnabled).ToList();
            try
            {
                ModService.SaveActiveMods(TxtZomboidPath.Text, enabled);
                UpdateStatus("Сохранено в default.txt (бэкап default.txt.bak создан).");
                MessageBox.Show("Сохранено! Включено модов: " + enabled.Count, "Готово");
            }
            catch (Exception ex) { MessageBox.Show("Ошибка: " + ex.Message); }
        }

        private void BtnLaunchGame_Click(object sender, RoutedEventArgs e) { OpenUrl("steam://rungameid/108600"); }

        private void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("Не удалось открыть: " + ex.Message); }
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) { RefreshModList(); }
        private void CmbFilter_SelectionChanged(object sender, SelectionChangedEventArgs e) { RefreshModList(); }
        private void ModCheckBox_Click(object sender, RoutedEventArgs e) { UpdateStatus(""); }

        private void BtnOpenSort_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SortWindow(_lastSortMode, _lastEnabledFirst) { Owner = this };
            if (dlg.ShowDialog() != true) return;

            _lastSortMode = dlg.SelectedMode;
            _lastEnabledFirst = dlg.EnabledFirst;

            if (_lastSortMode == "deps")
                _allMods = ModService.SortByDependencies(_allMods);
            else if (_lastSortMode == "category")
                _allMods = _lastEnabledFirst
                    ? _allMods.OrderBy(m => m.IsEnabled ? 0 : 1).ThenBy(m => m.Category).ThenBy(m => m.Name).ToList()
                    : _allMods.OrderBy(m => m.Category).ThenBy(m => m.Name).ToList();
            else if (_lastSortMode == "build")
                _allMods = _lastEnabledFirst
                    ? _allMods.OrderBy(m => m.IsEnabled ? 0 : 1).ThenByDescending(m => m.BuildVersion).ThenBy(m => m.Name).ToList()
                    : _allMods.OrderByDescending(m => m.BuildVersion).ThenBy(m => m.Name).ToList();
            else
                _allMods = _lastEnabledFirst
                    ? _allMods.OrderBy(m => m.IsEnabled ? 0 : 1).ThenBy(m => m.Name).ToList()
                    : _allMods.OrderBy(m => m.Name).ToList();

            RefreshModList();
            UpdateStatus("Сортировка применена.");
        }

        private void BtnMoveUp_Click(object sender, RoutedEventArgs e) { MoveSelectedMod(-1); }
        private void BtnMoveDown_Click(object sender, RoutedEventArgs e) { MoveSelectedMod(1); }

        private void MoveSelectedMod(int delta)
        {
            var sel = LstMods.SelectedItem as ModItem;
            if (sel == null) return;
            int idx = _allMods.IndexOf(sel);
            int next = idx + delta;
            if (next < 0 || next >= _allMods.Count) return;

            _allMods.RemoveAt(idx);
            _allMods.Insert(next, sel);
            RefreshModList();
            LstMods.SelectedItem = sel;
        }

        private void BtnEnableAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var m in _allMods) m.IsEnabled = true;
            RefreshModList();
            UpdateStatus("Все включены.");
        }

        private void BtnDisableAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var m in _allMods) m.IsEnabled = false;
            RefreshModList();
            UpdateStatus("Все выключены.");
        }

        private void LstMods_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var mod = LstMods.SelectedItem as ModItem;
            if (mod == null) return;

            TxtModName.Text = mod.Name;
            TxtModId.Text = "ID: " + mod.Id + "  |  " + mod.BuildVersion + "  |  " + mod.Category + "  |  " + mod.SourceLabel;
            TxtModRequires.Text = mod.Requires.Count > 0 ? string.Join(", ", mod.Requires) : "Нет";
            TxtModIncompatible.Text = mod.Incompatible.Count > 0 ? string.Join(", ", mod.Incompatible) : "Нет";
            TxtModDesc.Text = string.IsNullOrWhiteSpace(mod.Description) ? "Описание отсутствует." : mod.Description;

            ImgPoster.Source = null;
            if (!string.IsNullOrEmpty(mod.PosterPath) && File.Exists(mod.PosterPath))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(mod.PosterPath);
                    bmp.EndInit();
                    ImgPoster.Source = bmp;
                }
                catch { }
            }
        }

        private void BtnOpenModFolder_Click(object sender, RoutedEventArgs e)
        {
            var mod = LstMods.SelectedItem as ModItem;
            if (mod != null && Directory.Exists(mod.FolderPath)) Process.Start("explorer.exe", mod.FolderPath);
        }

        private void BtnOpenSteamPage_Click(object sender, RoutedEventArgs e)
        {
            var mod = LstMods.SelectedItem as ModItem;
            if (mod != null && !string.IsNullOrEmpty(mod.WorkshopId))
                OpenUrl("https://steamcommunity.com/sharedfiles/filedetails/?id=" + mod.WorkshopId);
            else MessageBox.Show("Это локальный мод, у него нет страницы в Steam.");
        }

        private void LoadPresetsUi()
        {
            _presets = ModService.LoadGamePresets(TxtZomboidPath.Text, _allMods);
            CmbPresets.ItemsSource = null;
            CmbPresets.ItemsSource = _presets;
            if (_presets.Count > 0) CmbPresets.SelectedIndex = 0;
        }

        private void BtnSavePreset_Click(object sender, RoutedEventArgs e)
        {
            var name = (TxtPresetName.Text ?? "").Trim();
            if (string.IsNullOrEmpty(name)) { MessageBox.Show("Введите название пресета!"); return; }

            var enabled = _allMods.Where(m => m.IsEnabled).ToList();
            _presets.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            _presets.Add(new PresetData
            {
                Name = name,
                Mods = enabled.Select(m => new FriendModEntry { Id = m.Id, Name = m.Name, WorkshopId = m.WorkshopId }).ToList()
            });

            ModService.SaveGamePresets(TxtZomboidPath.Text, _presets);
            LoadPresetsUi();
            CmbPresets.SelectedItem = _presets.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            TxtPresetName.Clear();
            UpdateStatus("Пресет \"" + name + "\" сохранён в игру.");
        }

        private void BtnApplyPreset_Click(object sender, RoutedEventArgs e)
        {
            var p = CmbPresets.SelectedItem as PresetData;
            if (p != null) ApplyPresetData(p);
        }

        private void BtnDeletePreset_Click(object sender, RoutedEventArgs e)
        {
            var p = CmbPresets.SelectedItem as PresetData;
            if (p == null) return;
            _presets.Remove(p);
            ModService.SaveGamePresets(TxtZomboidPath.Text, _presets);
            LoadPresetsUi();
            UpdateStatus("Пресет \"" + p.Name + "\" удалён.");
        }

        private void BtnExportFriend_Click(object sender, RoutedEventArgs e)
        {
            var enabled = _allMods.Where(m => m.IsEnabled).ToList();
            if (enabled.Count == 0) { MessageBox.Show("Включите хотя бы один мод."); return; }

            var dlg = new SaveFileDialog { Title = "Экспорт для друга", Filter = "JSON (*.json)|*.json", FileName = "pz_modpack.json" };
            if (dlg.ShowDialog() == true)
            {
                ModService.ExportForFriend(dlg.FileName, Path.GetFileNameWithoutExtension(dlg.FileName), enabled);
                UpdateStatus("Сборка экспортирована.");
            }
        }

        private void BtnImportFriend_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Title = "Импорт от друга", Filter = "JSON (*.json)|*.json" };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var imported = ModService.ImportFromFriend(dlg.FileName);
                if (imported != null && imported.Mods != null) ApplyPresetData(imported);
            }
            catch (Exception ex) { MessageBox.Show("Ошибка чтения JSON: " + ex.Message); }
        }

        private void ApplyPresetData(PresetData preset)
        {
            var modById = _allMods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var m in _allMods) m.IsEnabled = false;

            var ordered = new List<ModItem>();
            var missing = new List<FriendModEntry>();

            foreach (var entry in preset.Mods)
            {
                ModItem found;
                if (modById.TryGetValue(entry.Id, out found))
                {
                    found.IsEnabled = true;
                    if (!ordered.Contains(found)) ordered.Add(found);
                }
                else missing.Add(entry);
            }

            _allMods = ordered.Concat(_allMods.Where(m => !m.IsEnabled).OrderBy(m => m.Name)).ToList();
            LstMissingMods.ItemsSource = missing;
            TxtMissingTitle.Text = missing.Count > 0 ? "Не хватает модов (" + missing.Count + "):" : "Все моды установлены!";
            RefreshModList();
            UpdateStatus("Сборка \"" + preset.Name + "\": найдено " + ordered.Count + ", не хватает " + missing.Count);
        }

        private void BtnOpenMissingSteam_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            var url = btn != null ? btn.Tag as string : null;
            if (!string.IsNullOrEmpty(url)) OpenUrl(url);
            else MessageBox.Show("У этого мода нет Workshop ID.");
        }

        private void BtnOpenAllMissingSteam_Click(object sender, RoutedEventArgs e)
        {
            var missing = LstMissingMods.ItemsSource as List<FriendModEntry>;
            var links = missing != null ? missing.Where(m => !string.IsNullOrEmpty(m.WorkshopId)).ToList() : null;
            if (links == null || links.Count == 0) { MessageBox.Show("Недостающих модов со ссылками Steam нет."); return; }
            if (links.Count > 10 && MessageBox.Show("Открыть " + links.Count + " вкладок Steam?", "Подтверждение", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            foreach (var item in links) OpenUrl(item.SteamUrl);
        }

        private void BtnResolveDeps_Click(object sender, RoutedEventArgs e)
        {
            LstDiagnostics.ItemsSource = ModService.ResolveDependencies(_allMods);
            _allMods = ModService.SortByDependencies(_allMods);
            RefreshModList();
            RightTabs.SelectedIndex = 2;
            UpdateStatus("Зависимости проверены.");
        }

        private void BtnCheckConflicts_Click(object sender, RoutedEventArgs e)
        {
            LstDiagnostics.ItemsSource = ModService.DetectConflicts(_allMods);
            RightTabs.SelectedIndex = 2;
            UpdateStatus("Конфликты проверены.");
        }

        private void BtnClearLog_Click(object sender, RoutedEventArgs e) { LstDiagnostics.ItemsSource = null; }
    }
}
