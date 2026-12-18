using System.Collections.Generic;

namespace Pz_Manager
{
    public class ModItem
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string WorkshopId { get; set; } = "";
        public string Description { get; set; } = "";
        public string PosterPath { get; set; } = "";
        public string FolderPath { get; set; } = "";
        public bool IsEnabled { get; set; }
        public string BuildVersion { get; set; } = "B41";
        public string Category { get; set; } = "Геймплей";

        public List<string> Requires { get; set; } = new List<string>();
        public List<string> Incompatible { get; set; } = new List<string>();
        public List<string> LoadAfter { get; set; } = new List<string>();

        public string BadgeText
        {
            get { return BuildVersion + " • " + Category; }
        }

        public string SourceLabel
        {
            get
            {
                if (string.IsNullOrEmpty(WorkshopId))
                    return "Локальный";
                return "Workshop: " + WorkshopId;
            }
        }
    }

    public class PresetData
    {
        public string Name { get; set; } = "";
        public List<FriendModEntry> Mods { get; set; } = new List<FriendModEntry>();
    }

    public class FriendModEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string WorkshopId { get; set; } = "";

        public string SteamUrl
        {
            get
            {
                if (string.IsNullOrEmpty(WorkshopId))
                    return "";
                return "https://steamcommunity.com/sharedfiles/filedetails/?id=" + WorkshopId;
            }
        }
    }
}
