using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Pz_Manager
{
    public static class ModService
    {
        public static string FindSteamWorkshopPath()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    var steamPath = key?.GetValue("SteamPath") as string;
                    if (!string.IsNullOrEmpty(steamPath))
                    {
                        steamPath = steamPath.Replace('/', '\\');
                        var mainPath = Path.Combine(steamPath, @"steamapps\workshop\content\108600");
                        if (Directory.Exists(mainPath)) return mainPath;

                        var vdfPath = Path.Combine(steamPath, @"steamapps\libraryfolders.vdf");
                        if (File.Exists(vdfPath))
                        {
                            foreach (Match m in Regex.Matches(File.ReadAllText(vdfPath), "\"path\"\\s+\"([^\"]+)\""))
                            {
                                var wsPath = Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), @"steamapps\workshop\content\108600");
                                if (Directory.Exists(wsPath)) return wsPath;
                            }
                        }
                    }
                }
            }
            catch { }

            string[] defaultPaths =
            {
                @"C:\Program Files (x86)\Steam\steamapps\workshop\content\108600",
                @"C:\Program Files\Steam\steamapps\workshop\content\108600",
                @"D:\SteamLibrary\steamapps\workshop\content\108600"
            };
            return defaultPaths.FirstOrDefault(Directory.Exists) ?? defaultPaths[0];
        }

        public static string FindZomboidPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Zomboid");
        }

        public static bool IsGameRunning()
        {
            return Process.GetProcessesByName("ProjectZomboid64").Length > 0
                || Process.GetProcessesByName("ProjectZomboid32").Length > 0;
        }

        public static List<ModItem> LoadAllMods(string workshopPath, string zomboidPath)
        {
            var mods = new List<ModItem>();
            var addedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(workshopPath) && Directory.Exists(workshopPath))
            {
                foreach (var wsDir in Directory.GetDirectories(workshopPath))
                {
                    var modsSub = Path.Combine(wsDir, "mods");
                    if (Directory.Exists(modsSub))
                        ScanModsFolder(modsSub, Path.GetFileName(wsDir), mods, addedIds);
                }
            }

            var localMods = Path.Combine(zomboidPath ?? "", "mods");
            if (Directory.Exists(localMods))
                ScanModsFolder(localMods, "", mods, addedIds);

            var activeIds = LoadActiveModIds(zomboidPath);
            var orderMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < activeIds.Count; i++)
                if (!orderMap.ContainsKey(activeIds[i])) orderMap[activeIds[i]] = i;

            foreach (var mod in mods)
                mod.IsEnabled = orderMap.ContainsKey(mod.Id);

            return mods.OrderBy(m => m.IsEnabled ? 0 : 1).ThenBy(m => orderMap.ContainsKey(m.Id) ? orderMap[m.Id] : int.MaxValue).ThenBy(m => m.Name).ToList();
        }

        private static void ScanModsFolder(string rootFolder, string workshopId, List<ModItem> mods, HashSet<string> addedIds)
        {
            foreach (var modDir in Directory.GetDirectories(rootFolder))
            {
                bool hasRoot = File.Exists(Path.Combine(modDir, "mod.info"));
                var b42Dir = Directory.GetDirectories(modDir).Where(d => Path.GetFileName(d).StartsWith("42") && File.Exists(Path.Combine(d, "mod.info")))
                    .OrderByDescending(Path.GetFileName).FirstOrDefault();

                var commonDir = Path.Combine(modDir, "common");
                string contentRoot;
                string build;

                if (b42Dir != null)
                {
                    contentRoot = b42Dir;
                    build = hasRoot ? "B41 / B42" : "B42";
                }
                else if (hasRoot)
                {
                    contentRoot = modDir;
                    build = "B41";
                }
                else if (File.Exists(Path.Combine(commonDir, "mod.info")))
                {
                    contentRoot = commonDir;
                    build = "B42";
                }
                else continue;

                var mod = ParseModInfo(Path.Combine(contentRoot, "mod.info"), contentRoot, workshopId, build);
                if (mod != null && !string.IsNullOrWhiteSpace(mod.Id) && !addedIds.Contains(mod.Id))
                {
                    addedIds.Add(mod.Id);
                    mods.Add(mod);
                }
            }
        }

        private static ModItem ParseModInfo(string infoPath, string contentRoot, string workshopId, string build)
        {
            try
            {
                var mod = new ModItem { FolderPath = contentRoot, WorkshopId = workshopId, BuildVersion = build };
                foreach (var line in File.ReadAllLines(infoPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    var key = line.Substring(0, eq).Trim().ToLower();
                    var val = line.Substring(eq + 1).Trim();

                    if (key == "id") mod.Id = val;
                    else if (key == "name") mod.Name = val;
                    else if (key == "description") mod.Description += (mod.Description.Length > 0 ? "\n" : "") + val;
                    else if (key == "poster" && string.IsNullOrEmpty(mod.PosterPath))
                    {
                        var poster = Path.Combine(contentRoot, val);
                        if (File.Exists(poster)) mod.PosterPath = poster;
                    }
                    else if (key == "require") AddModIdList(mod.Requires, val);
                    else if (key == "incompatible") AddModIdList(mod.Incompatible, val);
                    else if (key == "loadafter") AddModIdList(mod.LoadAfter, val);
                }

                if (string.IsNullOrWhiteSpace(mod.Name)) mod.Name = mod.Id;
                mod.Category = DetectCategory(mod);
                return mod;
            }
            catch { return null; }
        }

        private static string DetectCategory(ModItem mod)
        {
            if (Directory.Exists(Path.Combine(mod.FolderPath, "media", "maps"))) return "Карта";
            var text = (mod.Name + " " + mod.Id + " " + mod.Description).ToLower();

            if (HasWord(text, "library", "framework", "modoptions", "shared", "core", "api", "lib")) return "Библиотека";
            if (HasWord(text, "vehicle", "car ", "cars", "truck", "trailer", "motor", "bus", "ki5", "filibuster")) return "Транспорт";
            if (HasWord(text, "weapon", "firearm", "gun", "ammo", "brita", "katana", "sword", "rifle")) return "Оружие";
            if (HasWord(text, "hud", " ui", "ui ", "menu", "icon", "moodle", "tooltip", "minimap", "combat text")) return "Интерфейс";
            if (HasWord(text, "cloth", "armor", "backpack", "bag", "hair", "hat", "outfit")) return "Одежда";
            return "Геймплей";
        }

        private static bool HasWord(string text, params string[] words)
        {
            foreach (var w in words)
                if (text.Contains(w)) return true;
            return false;
        }

        private static void AddModIdList(List<string> target, string raw)
        {
            foreach (var part in raw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var clean = part.Trim().TrimStart('\\', '/');
                if (!string.IsNullOrEmpty(clean) && !target.Contains(clean, StringComparer.OrdinalIgnoreCase))
                    target.Add(clean);
            }
        }

        public static List<string> LoadActiveModIds(string zomboidPath)
        {
            var ids = new List<string>();
            var path = Path.Combine(zomboidPath ?? "", "mods", "default.txt");
            if (!File.Exists(path)) return ids;

            foreach (var rawLine in File.ReadAllLines(path, Encoding.UTF8))
            {
                var line = rawLine.Trim();
                if (line.ToLower().StartsWith("mod") && line.Contains("="))
                {
                    var val = line.Substring(line.IndexOf('=') + 1).Trim().TrimEnd(',').Trim().TrimStart('\\');
                    if (!string.IsNullOrEmpty(val)) ids.Add(val);
                }
            }
            return ids;
        }

        public static void SaveActiveMods(string zomboidPath, List<ModItem> enabledMods)
        {
            var modsDir = Path.Combine(zomboidPath, "mods");
            Directory.CreateDirectory(modsDir);
            var path = Path.Combine(modsDir, "default.txt");
            if (File.Exists(path)) File.Copy(path, path + ".bak", true);

            var sb = new StringBuilder();
            sb.AppendLine("VERSION = 1,\n\nmods\n{");
            foreach (var mod in enabledMods)
                sb.AppendLine("\tmod = \\" + mod.Id + ",");
            sb.AppendLine("}\n\nmaps\n{\n}");

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public static List<string> ResolveDependencies(List<ModItem> allMods)
        {
            var report = new List<string>();
            var modById = allMods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
            bool changed = true;
            int count = 0;

            while (changed)
            {
                changed = false;
                foreach (var mod in allMods.Where(m => m.IsEnabled).ToList())
                {
                    foreach (var reqId in mod.Requires)
                    {
                        ModItem reqMod;
                        if (modById.TryGetValue(reqId, out reqMod))
                        {
                            if (!reqMod.IsEnabled)
                            {
                                reqMod.IsEnabled = true;
                                count++;
                                changed = true;
                                report.Add("[ВКЛЮЧЁН] " + reqMod.Name + " — нужен для " + mod.Name);
                            }
                        }
                        else
                        {
                            var msg = "[НЕ УСТАНОВЛЕН] Мод \"" + reqId + "\" — требуется для " + mod.Name;
                            if (!report.Contains(msg)) report.Add(msg);
                        }
                    }
                }
            }

            if (report.Count == 0) report.Add("Все зависимости в порядке!");
            else if (count > 0) report.Insert(0, "Автоматически включено зависимостей: " + count);
            return report;
        }

        public static List<string> DetectConflicts(List<ModItem> allMods)
        {
            var issues = new List<string>();
            var enabled = allMods.Where(m => m.IsEnabled).ToList();
            var enabledById = enabled.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);

            foreach (var mod in enabled)
                foreach (var badId in mod.Incompatible)
                {
                    ModItem other;
                    if (enabledById.TryGetValue(badId, out other))
                        issues.Add("[НЕСОВМЕСТИМЫ] " + mod.Name + " конфликтует с " + other.Name);
                }

            var fileOwners = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var mapOwners = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var mod in enabled)
            {
                var mediaDir = Path.Combine(mod.FolderPath, "media");
                if (!Directory.Exists(mediaDir)) continue;

                foreach (var sub in new[] { "lua", "scripts" })
                {
                    var subDir = Path.Combine(mediaDir, sub);
                    if (!Directory.Exists(subDir)) continue;
                    foreach (var file in Directory.GetFiles(subDir, "*.*", SearchOption.AllDirectories))
                    {
                        var rel = file.Substring(mediaDir.Length + 1);
                        if (!fileOwners.ContainsKey(rel)) fileOwners[rel] = new List<string>();
                        fileOwners[rel].Add(mod.Name);
                    }
                }

                var mapsDir = Path.Combine(mediaDir, "maps");
                if (Directory.Exists(mapsDir))
                {
                    foreach (var lot in Directory.GetFiles(mapsDir, "*.lotheader", SearchOption.AllDirectories))
                    {
                        var cell = Path.GetFileNameWithoutExtension(lot);
                        if (!mapOwners.ContainsKey(cell)) mapOwners[cell] = new List<string>();
                        if (!mapOwners[cell].Contains(mod.Name)) mapOwners[cell].Add(mod.Name);
                    }
                }
            }

            foreach (var p in fileOwners)
                if (p.Value.Count > 1) issues.Add("[КОНФЛИКТ ФАЙЛА] " + p.Key + " изменяют: " + string.Join(", ", p.Value));
            foreach (var p in mapOwners)
                if (p.Value.Count > 1) issues.Add("[НАЛОЖЕНИЕ КАРТ] Клетка " + p.Key + " занята: " + string.Join(", ", p.Value));

            if (issues.Count == 0) issues.Add("Конфликтов среди включённых модов не обнаружено!");
            return issues;
        }

        public static List<ModItem> SortByDependencies(List<ModItem> mods)
        {
            var modById = mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sorted = new List<ModItem>();

            foreach (var mod in mods.OrderBy(m => m.IsEnabled ? 0 : 1).ThenBy(m => m.Name))
                VisitForSort(mod, modById, visited, sorted, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

            return sorted.OrderBy(m => m.IsEnabled ? 0 : 1).ToList();
        }

        private static void VisitForSort(ModItem mod, Dictionary<string, ModItem> modById, HashSet<string> visited, List<ModItem> sorted, HashSet<string> inProgress)
        {
            if (visited.Contains(mod.Id) || inProgress.Contains(mod.Id)) return;
            inProgress.Add(mod.Id);

            foreach (var depId in mod.Requires.Concat(mod.LoadAfter))
            {
                ModItem dep;
                if (modById.TryGetValue(depId, out dep))
                    VisitForSort(dep, modById, visited, sorted, inProgress);
            }

            inProgress.Remove(mod.Id);
            visited.Add(mod.Id);
            sorted.Add(mod);
        }

        private static string GetPresetsPath(string zomboidPath)
        {
            return Path.Combine(zomboidPath ?? "", "Lua", "pz_modlist_settings.cfg");
        }

        public static List<PresetData> LoadGamePresets(string zomboidPath, List<ModItem> allMods)
        {
            var presets = new List<PresetData>();
            var cfgPath = GetPresetsPath(zomboidPath);
            if (!File.Exists(cfgPath)) return presets;

            var modById = allMods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(cfgPath, Encoding.UTF8))
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                var name = line.Substring(0, colon).Trim();
                if (name.ToLower() == "!fav!") continue;

                var preset = new PresetData { Name = name };
                foreach (var rawId in line.Substring(colon + 1).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var id = rawId.Trim().TrimStart('\\');
                    ModItem found;
                    if (modById.TryGetValue(id, out found))
                        preset.Mods.Add(new FriendModEntry { Id = found.Id, Name = found.Name, WorkshopId = found.WorkshopId });
                    else
                        preset.Mods.Add(new FriendModEntry { Id = id, Name = id });
                }
                presets.Add(preset);
            }
            return presets;
        }

        public static void SaveGamePresets(string zomboidPath, List<PresetData> presets)
        {
            var cfgPath = GetPresetsPath(zomboidPath);
            Directory.CreateDirectory(Path.GetDirectoryName(cfgPath));

            var favLine = "!fav!:";
            if (File.Exists(cfgPath))
            {
                File.Copy(cfgPath, cfgPath + ".bak", true);
                favLine = File.ReadAllLines(cfgPath, Encoding.UTF8)
                    .FirstOrDefault(l => l.Trim().ToLower().StartsWith("!fav!:")) ?? "!fav!:";
            }

            var sb = new StringBuilder();
            sb.AppendLine(favLine.Trim());
            foreach (var p in presets)
            {
                var ids = string.Join(";", p.Mods.Select(m => m.Id));
                sb.AppendLine(p.Name.Replace(":", "_").Trim() + ":" + (ids.Length > 0 ? ids + ";" : ""));
            }
            File.WriteAllText(cfgPath, sb.ToString(), new UTF8Encoding(false));
        }

        public static void ExportForFriend(string filePath, string name, List<ModItem> enabledMods)
        {
            var data = new PresetData
            {
                Name = name,
                Mods = enabledMods.Select(m => new FriendModEntry { Id = m.Id, Name = m.Name, WorkshopId = m.WorkshopId }).ToList()
            };
            File.WriteAllText(filePath, new JavaScriptSerializer().Serialize(data), Encoding.UTF8);
        }

        public static PresetData ImportFromFriend(string filePath)
        {
            return new JavaScriptSerializer().Deserialize<PresetData>(File.ReadAllText(filePath, Encoding.UTF8));
        }
    }
}
