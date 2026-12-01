using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace LumaCut
{
    public sealed class MonetPreset
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public string Seed { get; private set; }

        private readonly ReadOnlyDictionary<string, string> lightRoles;
        private readonly ReadOnlyDictionary<string, string> darkRoles;

        internal MonetPreset(string id, string name, string seed, string[,] roleColors)
        {
            Id = id;
            Name = name;
            Seed = seed;
            var light = new Dictionary<string, string>(StringComparer.Ordinal);
            var dark = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int row = 0; row < roleColors.GetLength(0); row++)
            {
                string role = roleColors[row, 0];
                light.Add(role, roleColors[row, 1]);
                dark.Add(role, roleColors[row, 2]);
            }
            lightRoles = new ReadOnlyDictionary<string, string>(light);
            darkRoles = new ReadOnlyDictionary<string, string>(dark);
        }

        public IReadOnlyDictionary<string, string> Roles(bool dark)
        {
            return dark ? darkRoles : lightRoles;
        }
    }

    public static class MonetColors
    {
        public static readonly IList<MonetPreset> Presets = Array.AsReadOnly(CreatePresets());

        public static MonetPreset Find(string id)
        {
            foreach (MonetPreset preset in Presets)
            {
                if (preset.Id == id)
                    return preset;
            }
            return Presets[0];
        }

        private static MonetPreset[] CreatePresets()
        {
            // Each row is an official role name followed by the light and dark sRGB colors.
            // BEGIN GENERATED PALETTES
            return new[]
            {
                new MonetPreset("slate", "石蓝", "#54759B", new[,]
                {
                    { "surface", "#F9F9FE", "#0C0E12" },
                    { "surfaceDim", "#D6DAE3", "#0C0E12" },
                    { "surfaceBright", "#F9F9FE", "#272C33" },
                    { "surfaceContainerLowest", "#FFFFFF", "#000000" },
                    { "surfaceContainerLow", "#F2F3FA", "#101418" },
                    { "surfaceContainer", "#EBEEF5", "#161A1F" },
                    { "surfaceContainerHigh", "#E5E8F0", "#1C2026" },
                    { "surfaceContainerHighest", "#DEE3EC", "#21262D" },
                    { "onSurface", "#2E333A", "#E1E5EF" },
                    { "onSurfaceVariant", "#5A5F67", "#A7ABB4" },
                    { "outline", "#767B83", "#71767E" },
                    { "outlineVariant", "#AEB2BB", "#434850" },
                    { "primary", "#3E6188", "#AEC9EB" },
                    { "onPrimary", "#F7F9FF", "#28425E" },
                    { "primaryContainer", "#A6C9F6", "#3B5472" },
                    { "onPrimaryContainer", "#1C4267", "#D2E5FF" },
                    { "secondary", "#536071", "#BAC7DB" },
                    { "onSecondary", "#F7F9FF", "#354151" },
                    { "secondaryContainer", "#D6E3F7", "#303C4C" },
                    { "onSecondaryContainer", "#465363", "#B3C0D3" },
                    { "tertiary", "#605A84", "#E3DBFF" },
                    { "onTertiary", "#FCF7FF", "#514B74" },
                    { "tertiaryContainer", "#D4CBFC", "#D4CBFC" },
                    { "onTertiaryContainer", "#48426B", "#48426B" },
                    { "error", "#A83836", "#FA746F" },
                    { "onError", "#FFF7F6", "#490006" },
                    { "errorContainer", "#FA746F", "#871F21" },
                    { "onErrorContainer", "#6E0A12", "#FF9993" },
                    { "inverseSurface", "#0C0E12", "#F9F9FE" },
                    { "inverseOnSurface", "#9B9DA1", "#535559" },
                    { "scrim", "#000000", "#000000" },
                    { "shadow", "#000000", "#000000" },
                }),
                new MonetPreset("moss", "苔绿", "#6D834B", new[,]
                {
                    { "surface", "#FAFAF0", "#0D0F0A" },
                    { "surfaceDim", "#D9DCCB", "#0D0F0A" },
                    { "surfaceBright", "#FAFAF0", "#2A2D23" },
                    { "surfaceContainerLowest", "#FFFFFF", "#000000" },
                    { "surfaceContainerLow", "#F4F4E8", "#12140D" },
                    { "surfaceContainer", "#EDEFE1", "#181B13" },
                    { "surfaceContainerHigh", "#E7E9DB", "#1E2118" },
                    { "surfaceContainerHighest", "#E1E4D4", "#23271D" },
                    { "onSurface", "#303429", "#E4E7D7" },
                    { "onSurfaceVariant", "#5D6154", "#A9AD9E" },
                    { "outline", "#797C6F", "#737769" },
                    { "outlineVariant", "#B0B4A4", "#46493D" },
                    { "primary", "#516631", "#BACD9A" },
                    { "onPrimary", "#EFFFD1", "#36451E" },
                    { "primaryContainer", "#D2ECA9", "#48582F" },
                    { "onPrimaryContainer", "#445825", "#D7EAB5" },
                    { "secondary", "#596249", "#C1CAAC" },
                    { "onSecondary", "#F3FDDC", "#3A432C" },
                    { "secondaryContainer", "#DDE7C7", "#363E28" },
                    { "onSecondaryContainer", "#4C553D", "#B9C3A5" },
                    { "tertiary", "#6C5F27", "#FFF6DF" },
                    { "onTertiary", "#FFF8EC", "#6A5D25" },
                    { "tertiaryContainer", "#FBE8A2", "#FBE8A2" },
                    { "onTertiaryContainer", "#61551E", "#61551E" },
                    { "error", "#A73B21", "#F97758" },
                    { "onError", "#FFF7F6", "#450900" },
                    { "errorContainer", "#FD795A", "#85230A" },
                    { "onErrorContainer", "#6E1400", "#FF9B82" },
                    { "inverseSurface", "#0D0F0A", "#FAFAF0" },
                    { "inverseOnSurface", "#9D9D95", "#54564F" },
                    { "scrim", "#000000", "#000000" },
                    { "shadow", "#000000", "#000000" },
                }),
                new MonetPreset("amber", "琥珀", "#B07D37", new[,]
                {
                    { "surface", "#FFF8F4", "#120D08" },
                    { "surfaceDim", "#E8D7C6", "#120D08" },
                    { "surfaceBright", "#FFF8F4", "#342A1F" },
                    { "surfaceContainerLowest", "#FFFFFF", "#000000" },
                    { "surfaceContainerLow", "#FFF1E5", "#18120B" },
                    { "surfaceContainer", "#FBEBDD", "#1F1810" },
                    { "surfaceContainerHigh", "#F5E6D6", "#261E15" },
                    { "surfaceContainerHighest", "#F1E0CE", "#2D2419" },
                    { "onSurface", "#3B3125", "#F4E3D1" },
                    { "onSurfaceVariant", "#695D50", "#B8A999" },
                    { "outline", "#86786A", "#817365" },
                    { "outlineVariant", "#BFAF9F", "#514639" },
                    { "primary", "#7F571E", "#EBBF89" },
                    { "onPrimary", "#FFF7F3", "#573A11" },
                    { "primaryContainer", "#FEC884", "#6C4C21" },
                    { "onPrimaryContainer", "#644007", "#FFDEB8" },
                    { "secondary", "#715B41", "#DEC2A2" },
                    { "onSecondary", "#FFF7F3", "#503D25" },
                    { "secondaryContainer", "#FCDEBC", "#4B3821" },
                    { "onSecondaryContainer", "#634E35", "#D7BB9B" },
                    { "tertiary", "#86523D", "#FFCCB9" },
                    { "onTertiary", "#FFF7F5", "#6F3E2A" },
                    { "tertiaryContainer", "#FFB99F", "#FFB99F" },
                    { "onTertiaryContainer", "#643522", "#643522" },
                    { "error", "#A73B21", "#F97758" },
                    { "onError", "#FFF7F6", "#450900" },
                    { "errorContainer", "#FD795A", "#85230A" },
                    { "onErrorContainer", "#6E1400", "#FF9B82" },
                    { "inverseSurface", "#120D08", "#FFF8F4" },
                    { "inverseOnSurface", "#A59B92", "#5B544C" },
                    { "scrim", "#000000", "#000000" },
                    { "shadow", "#000000", "#000000" },
                }),
                new MonetPreset("plum", "梅紫", "#8A6189", new[,]
                {
                    { "surface", "#FFF7FA", "#110D10" },
                    { "surfaceDim", "#E5D6E0", "#110D10" },
                    { "surfaceBright", "#FFF7FA", "#322931" },
                    { "surfaceContainerLowest", "#FFFFFF", "#000000" },
                    { "surfaceContainerLow", "#FDF0F7", "#171216" },
                    { "surfaceContainer", "#F7EAF2", "#1E181D" },
                    { "surfaceContainerHigh", "#F2E4ED", "#251D24" },
                    { "surfaceContainerHighest", "#EDDEE8", "#2C232B" },
                    { "onSurface", "#393037", "#F0E1EB" },
                    { "onSurfaceVariant", "#675C64", "#B5A7B1" },
                    { "outline", "#837780", "#7E727B" },
                    { "outlineVariant", "#BCAEB8", "#4F454D" },
                    { "primary", "#7A517A", "#E3BADF" },
                    { "onPrimary", "#FFF7FA", "#543654" },
                    { "primaryContainer", "#F8C4F4", "#684867" },
                    { "onPrimaryContainer", "#623B63", "#FFD7FA" },
                    { "secondary", "#6D596B", "#D8BFD4" },
                    { "onSecondary", "#FFF7FA", "#4C3A4B" },
                    { "secondaryContainer", "#F5DBF0", "#473646" },
                    { "onSecondaryContainer", "#5F4C5D", "#D1B8CD" },
                    { "tertiary", "#865057", "#FFCAD0" },
                    { "onTertiary", "#FFF7F7", "#6E3C44" },
                    { "tertiaryContainer", "#FDB7BF", "#FDB7BF" },
                    { "onTertiaryContainer", "#64333B", "#64333B" },
                    { "error", "#A8364B", "#F97386" },
                    { "onError", "#FFF7F7", "#490013" },
                    { "errorContainer", "#F97386", "#871C34" },
                    { "onErrorContainer", "#6E0523", "#FF97A3" },
                    { "inverseSurface", "#110D10", "#FFF7FA" },
                    { "inverseOnSurface", "#A39BA0", "#5A5358" },
                    { "scrim", "#000000", "#000000" },
                    { "shadow", "#000000", "#000000" },
                }),
                new MonetPreset("clay", "砖红", "#AF6559", new[,]
                {
                    { "surface", "#FFF8F6", "#130D0B" },
                    { "surfaceDim", "#EDD5D1", "#130D0B" },
                    { "surfaceBright", "#FFF8F6", "#372926" },
                    { "surfaceContainerLowest", "#FFFFFF", "#000000" },
                    { "surfaceContainerLow", "#FFF0EE", "#1A1110" },
                    { "surfaceContainer", "#FEE9E6", "#221715" },
                    { "surfaceContainerHigh", "#FAE3E0", "#291D1B" },
                    { "surfaceContainerHighest", "#F6DDD9", "#302220" },
                    { "onSurface", "#3E2F2C", "#F9E0DC" },
                    { "onSurfaceVariant", "#6D5B58", "#BCA6A2" },
                    { "outline", "#8A7673", "#84716E" },
                    { "outlineVariant", "#C3ADA9", "#554441" },
                    { "primary", "#8C4E44", "#F9B6AB" },
                    { "onPrimary", "#FFF7F6", "#61342C" },
                    { "primaryContainer", "#FAAA9D", "#76453D" },
                    { "onPrimaryContainer", "#602B22", "#FFDBD5" },
                    { "secondary", "#785752", "#E7BDB6" },
                    { "onSecondary", "#FFF7F6", "#563934" },
                    { "secondaryContainer", "#FFDAD4", "#513430" },
                    { "onSecondaryContainer", "#694A45", "#DFB6AF" },
                    { "tertiary", "#7A5927", "#FFE1BA" },
                    { "onTertiary", "#FFF8F2", "#6D4E1C" },
                    { "tertiaryContainer", "#FDD092", "#FDD092" },
                    { "onTertiaryContainer", "#634514", "#634514" },
                    { "error", "#A8364B", "#F97386" },
                    { "onError", "#FFF7F7", "#490013" },
                    { "errorContainer", "#F97386", "#871C34" },
                    { "onErrorContainer", "#6E0523", "#FF97A3" },
                    { "inverseSurface", "#130D0B", "#FFF8F6" },
                    { "inverseOnSurface", "#A79A98", "#5D5351" },
                    { "scrim", "#000000", "#000000" },
                    { "shadow", "#000000", "#000000" },
                }),
            };
            // END GENERATED PALETTES
        }
    }
}
