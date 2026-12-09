using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    internal sealed class HomePreset
    {
        private const string UltimateId = "ultimate";
        internal readonly string Id, Mode, Detail, FrameRate;
        internal readonly bool SeriesS;
        internal readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.Ordinal);

        private HomePreset(string id, bool seriesS, string mode, string detail, string frameRate = null)
        {
            Id = id;
            SeriesS = seriesS;
            Mode = UiText.T(mode);
            Detail = UiText.T(detail);
            FrameRate = frameRate;
        }

        internal bool IsUltimate { get { return Id == UltimateId; } }
        internal string Name { get { return IsUltimate ? Mode : (SeriesS ? "Series S" : "Series X") + " · " + Mode; } }
        internal string FrameHint { get { return UiText.T(FrameRate == null ? "沿用当前帧率上限" : "启动帧率上限 60 FPS"); } }

        internal static readonly HomePreset[] All = BuildPresets();

        private static HomePreset[] BuildPresets()
        {
            var presets = new[]
            {
                new HomePreset("larpcity-x-quality", false, "画质模式", "极高水面与光照，水面反射 2048 × 1024"),
                new HomePreset("larpcity-x-performance", false, "性能模式", "高太阳阴影，水面反射 1024 × 512", "60"),
                new HomePreset("larpcity-s-quality", true, "画质模式", "高水面质量，水面反射 1024 × 512"),
                new HomePreset("larpcity-s-performance", true, "性能模式", "降低局部阴影和体积光，水面反射 512 × 256", "60")
            };
            // Observed values from LarpCity 1.2.6. A null entry leaves that setting as it is.
            string[,] settings =
            {
                { "motion_blur", "off", "off", "off", "off" },
                { "directional_shadow_quality", "high", "high", "medium", "medium" },
                { "local_shadow_quality", "high", "medium", "medium", "low" },
                { "shadow_soft_shadows", "high", "medium", "medium", "low" },
                { "shadow_alpha_shadow_quality", "high", null, null, null },
                { "reflection_quality", "high", "medium", "medium", "low" },
                { "mirror_quality", "high", null, null, null },
                { "global_illumination_quality", "high", "high", "medium", "medium" },
                { "lighting_quality", "ultra", "high", "high", "medium" },
                { "water_quality", "ultra", "high", "high", "medium" },
                { "water_lighting_quality", "ultra", "high", "medium", "medium" },
                { "water_reflection_ssr", "on", "on", "on", "on" },
                { "water_reflection_res_x", "2048", "1024", "1024", "512" },
                { "water_reflection_res_y", "1024", "512", "512", "256" },
                { "water_tessellation_quality", "high", null, null, null },
                { "volumetrics_quality", "high", "medium", "medium", "low" },
                { "imposter_quality", "ultra", "high", "high", "medium" },
                { "particle_quality", "high", "medium", "medium", "medium" },
                { "tree_quality", "high", "medium", "medium", "medium" },
                { "fur_display_quality", "high", null, null, null },
                { "pom_quality", "high", "medium", "medium", "medium" },
                { "tessellation", "high", null, "medium", "medium" }
            };
            for (int row = 0; row < settings.GetLength(0); row++)
            {
                for (int i = 0; i < presets.Length; i++)
                {
                    string value = settings[row, i + 1];
                    if (value != null) presets[i].Values.Add(settings[row, 0], value);
                }
            }
            return presets.Concat(new[] { BuildUltimatePreset() }).ToArray();
        }

        private static HomePreset BuildUltimatePreset()
        {
            var preset = new HomePreset(UltimateId, false, "终极档", "Series X · 原生 4K · 最高画质与视距");
            var values = preset.Values;
            foreach (var option in GraphicsOption.ReadCatalog().Where(option => option.Accepts("ultra")))
                values.Add(option.Key, "ultra");

            values.Add("resolution", "3840x2160");
            values.Add("scaling_mode", "1/1");
            values.Add("upscaler", "dlss");
            values.Add("upscaler_mode", "native");
            values.Add("frame_generator", "dlss");
            values.Add("texture_detail", "full");
            values.Add("graphics_quality_preset", "3");
            values.Add("motion_blur", "on");
            values.Add("motion_blur_limit", "32");
            values.Add("motion_blur_scale", "2");
            values.Add("reflex", "boost");
            values.Add("damage_models_enabled", "on");
            values.Add("rt_lod_light_shadows", "on");
            values.Add("rt_dynamic_shadows", "on");
            values.Add("shadow_alpha_tinted_shadows", "on");
            values.Add("shadow_long_shadows", "on");
            values.Add("shadow_particle_shadows", "on");
            values.Add("tree_tessellation_enabled", "on");
            values.Add("volumetrics_raymarch_resolution_unclamped", "on");
            values.Add("water_reflection_ssr", "on");
            values.Add("map_msaa", "on");
            values.Add("vrs_enabled", "off"); // Shade every pixel.
            values.Add("decoration_resolution_shift", "0");
            values.Add("directional_screen_space_shadow_quality", "3");
            values.Add("grass_lod", "4");
            values.Add("lod_scale", "4");
            values.Add("tex_lod_scale_global", "4");
            values.Add("tex_lod_scale_mat_high", "1");
            values.Add("tex_lod_scale_mat_med", "2");
            values.Add("tex_lod_scale_mat_low", "4");
            values.Add("tex_lod_scale_buildings", "4");
            values.Add("tex_lod_scale_objects", "4");
            values.Add("tex_lod_scale_hd", "4");
            values.Add("tex_lod_scale_orphan_hd", "4");
            values.Add("tex_lod_scale_lod", "8");
            values.Add("tex_lod_scale_slod1", "16");
            values.Add("tex_lod_scale_slod2", "32");
            values.Add("tex_lod_scale_slod3", "64");
            values.Add("tex_lod_scale_slod4", "128");
            values.Add("small_cull_threshold", "0");
            values.Add("max_tex_upgrades_per_frame", "40");
            values.Add("lens_flares_screen_res_div_exponent", "0");
            values.Add("ssro_sample_count", "8");
            values.Add("vehicle_lod_bias", "1");
            values.Add("vehicle_hd_count", "8");
            values.Add("water_reflection_res_x", "2048");
            values.Add("water_reflection_res_y", "1024");
            values.Add("world_height_shadow_quality", "3");
            return preset;
        }

        internal string FrameGeneration(IniDocument baseline, ISet<string> multiFrameBackends)
        {
            if (IsUltimate) return "4x";
            return FrameRate != null && multiFrameBackends.Contains(baseline.Get("frame_generator")) ? "3x" : "2x";
        }

        private IEnumerable<KeyValuePair<string, string>> Targets(IniDocument baseline, ISet<string> multiFrameBackends)
        {
            return Values.Concat(new[] { new KeyValuePair<string, string>("frame_generation", FrameGeneration(baseline, multiFrameBackends)) });
        }

        internal Dictionary<string, string> Changes(IniDocument baseline, IEnumerable<GraphicsOption> catalog, ISet<string> multiFrameBackends)
        {
            var supported = catalog.ToDictionary(option => option.Key, StringComparer.Ordinal);
            var changes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in Targets(baseline, multiFrameBackends))
            {
                GraphicsOption option;
                if (!supported.TryGetValue(pair.Key, out option) || !option.Accepts(pair.Value))
                    throw new IOException(UiText.T("当前画面选项表不支持预设项") + " " + pair.Key + " = " + pair.Value);
                if (!String.Equals(baseline.Get(pair.Key), pair.Value, StringComparison.OrdinalIgnoreCase))
                    changes.Add(pair.Key, pair.Value);
            }
            return changes;
        }

        internal bool Matches(IniDocument baseline, string frameOverride, ISet<string> multiFrameBackends)
        {
            return (FrameRate == null || FrameRate == frameOverride) &&
                Targets(baseline, multiFrameBackends).All(pair => String.Equals(baseline.Get(pair.Key), pair.Value, StringComparison.OrdinalIgnoreCase));
        }
    }

    internal sealed partial class GameFiles
    {
        private static readonly Regex MultiFrameCapability = new Regex(
            @"^dlss\s+frame generation by (?<backend>\S+) available: at most \d+ generated to each frame of the title \((?:[3-9]|[1-9]\d+)x\)",
            RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal ISet<string> ReadMultiFrameBackends()
        {
            var backends = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string log;
            try { log = ReadDiagnosisLog(LogPath); }
            catch (IOException) { return backends; }
            catch (UnauthorizedAccessException) { return backends; }
            foreach (Match match in MultiFrameCapability.Matches(log))
                backends.Add(match.Groups["backend"].Value);
            return backends;
        }
    }
}
