using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace BedrockHotDrop
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new HotDropForm());
        }
    }

    public record PackInfo(string Name, string Uuid, int[] Version, string Type, string FolderPath);
    public record WorldEntry(string Name, string FolderPath);

    public class HotDropForm : Form
    {
        // Minimalist Dark Palette
        private static readonly Color CanvasBg = Color.FromArgb(14, 15, 19);
        private static readonly Color SurfaceBg = Color.FromArgb(21, 23, 29);
        private static readonly Color ElevatedBg = Color.FromArgb(28, 31, 39);
        private static readonly Color HairlineBorder = Color.FromArgb(44, 48, 60);
        private static readonly Color AccentCyan = Color.FromArgb(56, 189, 248);
        private static readonly Color AccentCyanHover = Color.FromArgb(86, 204, 255);
        private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
        private static readonly Color TextMuted = Color.FromArgb(100, 116, 139);
        private static readonly Color ActiveGreen = Color.FromArgb(52, 211, 153);
        private static readonly Color InkOnAccent = Color.FromArgb(10, 14, 20);

        private readonly Panel dropZone;
        private readonly Label pathLabel;
        private readonly ComboBox worldSelector;
        private readonly CheckedListBox packList;
        private readonly Button applyWorldBtn;
        private readonly Button refreshBtn;
        private readonly Button selectAllBtn;
        private readonly Button clearAllBtn;
        private readonly ListBox logBox;
        private readonly CheckBox topMostCheck;

        private string? comMojangPath;
        private List<WorldEntry> worlds = new();
        private List<PackInfo> installedPacks = new();
        private bool isDragHovering;

        public HotDropForm()
        {
            Text = "Bedrock Hot-Drop";
            ClientSize = new Size(500, 628);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = CanvasBg;
            ForeColor = TextPrimary;
            TopMost = true;
            DoubleBuffered = true;

            comMojangPath = DetectComMojangPath();

            // Header
            var titleLabel = new Label
            {
                Text = "Bedrock Hot-Drop",
                Font = new Font("Segoe UI Semibold", 13.5F, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(24, 18),
                AutoSize = true
            };

            var subtitleLabel = new Label
            {
                Text = "Addon Importer & World Pack Manager",
                Font = new Font("Segoe UI", 8.5F),
                ForeColor = TextSecondary,
                Location = new Point(24, 42),
                AutoSize = true
            };

            topMostCheck = new CheckBox
            {
                Text = "Always on top",
                Checked = true,
                ForeColor = TextSecondary,
                Font = new Font("Segoe UI", 8.5F),
                Location = new Point(372, 24),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            topMostCheck.CheckedChanged += (_, _) => TopMost = topMostCheck.Checked;

            // Drop Zone
            dropZone = new Panel
            {
                Location = new Point(24, 72),
                Size = new Size(452, 108),
                BackColor = SurfaceBg,
                AllowDrop = true,
                Cursor = Cursors.Hand
            };
            dropZone.Paint += DropZone_Paint;
            dropZone.DragEnter += DropZone_DragEnter;
            dropZone.DragLeave += (_, _) =>
            {
                isDragHovering = false;
                dropZone.Invalidate();
            };
            dropZone.DragDrop += DropZone_DragDrop;
            dropZone.Click += (_, _) => BrowseAndImport();

            var dropHint = new Label
            {
                Text = "Drop .mcaddon, .mcpack, or .zip files here\nor click to browse",
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = TextPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                Cursor = Cursors.Hand,
                AllowDrop = true
            };
            dropHint.DragEnter += DropZone_DragEnter;
            dropHint.DragLeave += (_, _) =>
            {
                isDragHovering = false;
                dropZone.Invalidate();
            };
            dropHint.DragDrop += DropZone_DragDrop;
            dropHint.Click += (_, _) => BrowseAndImport();
            dropZone.Controls.Add(dropHint);

            // Target Path Status
            pathLabel = new Label
            {
                Text = comMojangPath != null
                    ? comMojangPath
                    : "com.mojang not found — launch Minecraft Bedrock once first.",
                Font = new Font("Segoe UI", 7.8F),
                ForeColor = comMojangPath != null ? TextMuted : Color.FromArgb(248, 113, 113),
                Location = new Point(24, 186),
                Size = new Size(452, 20),
                TextAlign = ContentAlignment.MiddleLeft
            };

            // World Packs Section Header & Quick Actions
            var worldHeader = new Label
            {
                Text = "WORLD PACKS",
                Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
                ForeColor = TextSecondary,
                Location = new Point(24, 218),
                AutoSize = true
            };

            selectAllBtn = CreateSubtleButton("All", 358, 214, 52, 22);
            selectAllBtn.Click += (_, _) => SetAllPacksChecked(true);

            clearAllBtn = CreateSubtleButton("None", 416, 214, 60, 22);
            clearAllBtn.Click += (_, _) => SetAllPacksChecked(false);

            // World Selector & Refresh
            worldSelector = new ComboBox
            {
                Location = new Point(24, 244),
                Size = new Size(360, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = SurfaceBg,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F)
            };
            worldSelector.SelectedIndexChanged += (_, _) => RefreshCheckedStatesForSelectedWorld();

            refreshBtn = CreateSubtleButton("Refresh", 392, 244, 84, 28);
            refreshBtn.Click += (_, _) => LoadWorldsAndPacks();

            // Pack List
            packList = new CheckedListBox
            {
                Location = new Point(24, 280),
                Size = new Size(452, 152),
                BackColor = SurfaceBg,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                CheckOnClick = true,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 28,
                Font = new Font("Segoe UI", 9F)
            };
            packList.DrawItem += PackList_DrawItem;

            // Primary Apply Action
            applyWorldBtn = new Button
            {
                Text = "Apply to World",
                Location = new Point(24, 442),
                Size = new Size(452, 34),
                BackColor = AccentCyan,
                ForeColor = InkOnAccent,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold)
            };
            applyWorldBtn.FlatAppearance.BorderSize = 0;
            applyWorldBtn.FlatAppearance.MouseOverBackColor = AccentCyanHover;
            applyWorldBtn.Click += (_, _) => ApplyPacksToWorld();

            // Activity Log
            logBox = new ListBox
            {
                Location = new Point(24, 486),
                Size = new Size(452, 118),
                BackColor = SurfaceBg,
                ForeColor = TextSecondary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.2F),
                IntegralHeight = false
            };

            Controls.AddRange(new Control[]
            {
                titleLabel, subtitleLabel, topMostCheck,
                dropZone, pathLabel,
                worldHeader, selectAllBtn, clearAllBtn,
                worldSelector, refreshBtn, packList, applyWorldBtn, logBox
            });

            if (comMojangPath != null)
            {
                LoadWorldsAndPacks();
                Log("Ready.");
            }
            else
            {
                Log("Could not locate com.mojang folder.");
            }
        }

        private static Button CreateSubtleButton(string text, int x, int y, int width, int height)
        {
            var btn = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, height),
                BackColor = ElevatedBg,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.2F)
            };
            btn.FlatAppearance.BorderColor = HairlineBorder;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(36, 40, 50);
            return btn;
        }

        private void DropZone_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(1, 1, dropZone.Width - 2, dropZone.Height - 2);
            using var bgBrush = new SolidBrush(isDragHovering ? ElevatedBg : SurfaceBg);
            g.FillRectangle(bgBrush, rect);

            Color borderColor = isDragHovering ? AccentCyan : HairlineBorder;
            using var pen = new Pen(borderColor, isDragHovering ? 1.5f : 1f)
            {
                DashStyle = DashStyle.Dash,
                DashPattern = new[] { 5f, 4f }
            };
            g.DrawRectangle(pen, 2, 2, dropZone.Width - 5, dropZone.Height - 5);
        }

        private void PackList_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= installedPacks.Count) return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var pack = installedPacks[e.Index];
            bool isChecked = packList.GetItemChecked(e.Index);
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            Color rowColor = isSelected ? ElevatedBg : SurfaceBg;
            using (var bg = new SolidBrush(rowColor))
                g.FillRectangle(bg, e.Bounds);

            using (var divider = new Pen(HairlineBorder, 1))
                g.DrawLine(divider, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            // Minimal status dot + label
            int dotSize = 8;
            var dotRect = new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + (e.Bounds.Height - dotSize) / 2, dotSize, dotSize);
            using (var dotBrush = new SolidBrush(isChecked ? ActiveGreen : Color.FromArgb(60, 66, 82)))
                g.FillEllipse(dotBrush, dotRect);

            string typeTag = pack.Type == "resources" ? "RP" : "BP";
            string text = $"{typeTag}  •  {pack.Name}  (v{string.Join(".", pack.Version)})";
            var textRect = new Rectangle(e.Bounds.Left + 28, e.Bounds.Top, e.Bounds.Width - 84, e.Bounds.Height);

            TextRenderer.DrawText(
                g,
                text,
                new Font("Segoe UI", 8.8F, isChecked ? FontStyle.Bold : FontStyle.Regular),
                textRect,
                isChecked ? TextPrimary : TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            var stateRect = new Rectangle(e.Bounds.Right - 52, e.Bounds.Top, 42, e.Bounds.Height);
            TextRenderer.DrawText(
                g,
                isChecked ? "Active" : "Off",
                new Font("Segoe UI", 8F),
                stateRect,
                isChecked ? ActiveGreen : TextMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        private void SetAllPacksChecked(bool state)
        {
            for (int i = 0; i < packList.Items.Count; i++)
                packList.SetItemChecked(i, state);
            packList.Invalidate();
        }

        private void DropZone_DragEnter(object? sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                isDragHovering = true;
                dropZone.Invalidate();
            }
        }

        private void DropZone_DragDrop(object? sender, DragEventArgs e)
        {
            isDragHovering = false;
            dropZone.Invalidate();
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
                ProcessDroppedFiles(files);
        }

        private void BrowseAndImport()
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Select Bedrock Add-on Files",
                Filter = "Bedrock Add-ons (*.mcaddon;*.mcpack;*.zip)|*.mcaddon;*.mcpack;*.zip|All files (*.*)|*.*",
                Multiselect = true
            };
            if (dialog.ShowDialog() == DialogResult.OK)
                ProcessDroppedFiles(dialog.FileNames);
        }

        private void ProcessDroppedFiles(IEnumerable<string> files)
        {
            if (comMojangPath == null)
            {
                Log("com.mojang path not found.");
                return;
            }

            foreach (string file in files)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext is ".mcaddon" or ".mcpack" or ".zip")
                    ImportArchive(file, comMojangPath);
                else
                    Log($"Skipped unsupported file: {Path.GetFileName(file)}");
            }

            LoadWorldsAndPacks();
        }

        private void ImportArchive(string archivePath, string targetComMojang)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "BedrockHotDrop_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                ZipFile.ExtractToDirectory(archivePath, tempDir);

                foreach (string nestedZip in Directory.GetFiles(tempDir, "*.*", SearchOption.AllDirectories)
                             .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".mcpack" or ".zip"))
                {
                    string nestedOut = Path.Combine(tempDir, "nested_" + Path.GetFileNameWithoutExtension(nestedZip) + "_" + Guid.NewGuid().ToString("N")[..6]);
                    Directory.CreateDirectory(nestedOut);
                    ZipFile.ExtractToDirectory(nestedZip, nestedOut);
                }

                var manifests = Directory.GetFiles(tempDir, "manifest.json", SearchOption.AllDirectories);
                if (manifests.Length == 0)
                {
                    Log($"No manifest.json found in {Path.GetFileName(archivePath)}");
                    return;
                }

                foreach (string manifestPath in manifests)
                {
                    string packRoot = Path.GetDirectoryName(manifestPath)!;
                    var info = ParseManifest(manifestPath, packRoot);
                    if (info == null) continue;

                    string subFolder = info.Type switch
                    {
                        "resources" => "development_resource_packs",
                        "data" or "script" => "development_behavior_packs",
                        "skin_pack" => "skin_packs",
                        _ => "development_behavior_packs"
                    };

                    string safeFolder = SanitizeFolderName($"{info.Name}_{info.Uuid[..8]}");
                    string destDir = Path.Combine(targetComMojang, subFolder, safeFolder);

                    if (Directory.Exists(destDir))
                        Directory.Delete(destDir, true);

                    CopyDirectory(packRoot, destDir);
                    Log($"Installed '{info.Name}' -> {subFolder}");
                }
            }
            catch (Exception ex)
            {
                Log($"Error: {ex.Message}");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        private void LoadWorldsAndPacks()
        {
            if (comMojangPath == null) return;

            string? previousWorldPath = worldSelector.SelectedIndex >= 0 && worldSelector.SelectedIndex < worlds.Count
                ? worlds[worldSelector.SelectedIndex].FolderPath
                : null;

            worlds.Clear();
            worldSelector.Items.Clear();

            string worldsDir = Path.Combine(comMojangPath, "minecraftWorlds");
            if (Directory.Exists(worldsDir))
            {
                foreach (string dir in Directory.GetDirectories(worldsDir))
                {
                    string levelNameFile = Path.Combine(dir, "levelname.txt");
                    string worldName = File.Exists(levelNameFile)
                        ? File.ReadAllText(levelNameFile).Trim()
                        : Path.GetFileName(dir);

                    worlds.Add(new WorldEntry(worldName, dir));
                    worldSelector.Items.Add($"{worldName} ({Path.GetFileName(dir)})");
                }
            }

            installedPacks.Clear();
            packList.Items.Clear();

            string[] packDirs =
            {
                "development_behavior_packs",
                "behavior_packs",
                "development_resource_packs",
                "resource_packs"
            };

            foreach (string sub in packDirs)
            {
                string fullSub = Path.Combine(comMojangPath, sub);
                if (!Directory.Exists(fullSub)) continue;

                foreach (string packFolder in Directory.GetDirectories(fullSub))
                {
                    string manifestPath = Path.Combine(packFolder, "manifest.json");
                    if (!File.Exists(manifestPath)) continue;

                    var info = ParseManifest(manifestPath, packFolder);
                    if (info == null) continue;

                    if (installedPacks.Any(p => p.Uuid.Equals(info.Uuid, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    installedPacks.Add(info);
                    packList.Items.Add(info);
                }
            }

            if (worlds.Count > 0)
            {
                int restoreIdx = previousWorldPath != null
                    ? worlds.FindIndex(w => w.FolderPath == previousWorldPath)
                    : 0;
                worldSelector.SelectedIndex = restoreIdx >= 0 ? restoreIdx : 0;
            }
        }

        private void RefreshCheckedStatesForSelectedWorld()
        {
            if (worldSelector.SelectedIndex < 0 || worldSelector.SelectedIndex >= worlds.Count) return;
            string worldDir = worlds[worldSelector.SelectedIndex].FolderPath;

            var activeUuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string jsonName in new[] { "world_behavior_packs.json", "world_resource_packs.json" })
            {
                string file = Path.Combine(worldDir, jsonName);
                if (!File.Exists(file)) continue;

                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true
                    });
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in doc.RootElement.EnumerateArray())
                        {
                            if (item.TryGetProperty("pack_id", out var idProp) && idProp.GetString() is string id)
                                activeUuids.Add(id);
                        }
                    }
                }
                catch { /* ignore malformed world json */ }
            }

            for (int i = 0; i < installedPacks.Count; i++)
                packList.SetItemChecked(i, activeUuids.Contains(installedPacks[i].Uuid));

            packList.Invalidate();
        }

        private void ApplyPacksToWorld()
        {
            if (worldSelector.SelectedIndex < 0 || worldSelector.SelectedIndex >= worlds.Count)
            {
                Log("Select a world first.");
                return;
            }

            var world = worlds[worldSelector.SelectedIndex];
            var bpArray = new JsonArray();
            var rpArray = new JsonArray();

            for (int i = 0; i < installedPacks.Count; i++)
            {
                if (!packList.GetItemChecked(i)) continue;
                var pack = installedPacks[i];

                var entry = new JsonObject
                {
                    ["pack_id"] = pack.Uuid,
                    ["version"] = new JsonArray(pack.Version.Select(v => JsonValue.Create(v)).ToArray())
                };

                if (pack.Type == "resources")
                    rpArray.Add(entry);
                else
                    bpArray.Add(entry);
            }

            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(Path.Combine(world.FolderPath, "world_behavior_packs.json"), bpArray.ToJsonString(options));
            File.WriteAllText(Path.Combine(world.FolderPath, "world_resource_packs.json"), rpArray.ToJsonString(options));

            Log($"Applied {bpArray.Count} BP and {rpArray.Count} RP to '{world.Name}'.");
        }

        private static PackInfo? ParseManifest(string manifestPath, string packRoot)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath), new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });

                if (!doc.RootElement.TryGetProperty("header", out var header)) return null;

                string uuid = header.TryGetProperty("uuid", out var u) ? (u.GetString() ?? "") : "";
                if (string.IsNullOrWhiteSpace(uuid)) return null;

                string name = Path.GetFileName(packRoot);
                if (header.TryGetProperty("name", out var n))
                {
                    string? parsed = n.GetString();
                    if (!string.IsNullOrWhiteSpace(parsed) && !parsed.StartsWith("pack."))
                        name = parsed;
                }

                int[] version = { 1, 0, 0 };
                if (header.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Array)
                {
                    var nums = v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetInt32()).ToArray();
                    if (nums.Length == 3) version = nums;
                }

                string type = "data";
                if (doc.RootElement.TryGetProperty("modules", out var modules) &&
                    modules.ValueKind == JsonValueKind.Array &&
                    modules.GetArrayLength() > 0 &&
                    modules[0].TryGetProperty("type", out var t))
                {
                    type = t.GetString() ?? "data";
                }

                return new PackInfo(name, uuid, version, type, packRoot);
            }
            catch
            {
                return null;
            }
        }

        private static string? DetectComMojangPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            string gdkShared = Path.Combine(appData, "Minecraft Bedrock", "users", "shared", "games", "com.mojang");
            if (Directory.Exists(gdkShared)) return gdkShared;

            string uwpPath = Path.Combine(localAppData, "Packages", "Microsoft.MinecraftUWP_8wekyb3d8bbwe", "LocalState", "games", "com.mojang");
            if (Directory.Exists(uwpPath)) return uwpPath;

            return null;
        }

        private static string SanitizeFolderName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Trim();
        }

        private static void CopyDirectory(string sourceDir, string destinationDir)
        {
            Directory.CreateDirectory(destinationDir);
            foreach (string file in Directory.GetFiles(sourceDir))
                File.Copy(file, Path.Combine(destinationDir, Path.GetFileName(file)), true);

            foreach (string dir in Directory.GetDirectories(sourceDir))
                CopyDirectory(dir, Path.Combine(destinationDir, Path.GetFileName(dir)));
        }

        private void Log(string msg)
        {
            logBox.Items.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {msg}");
        }
    }
}
