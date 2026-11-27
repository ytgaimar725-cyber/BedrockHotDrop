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
        private readonly Panel dropZone;
        private readonly Label pathLabel;
        private readonly ComboBox worldSelector;
        private readonly CheckedListBox packList;
        private readonly Button applyWorldBtn;
        private readonly Button refreshBtn;
        private readonly ListBox logBox;
        private readonly CheckBox topMostCheck;

        private string? comMojangPath;
        private List<WorldEntry> worlds = new();
        private List<PackInfo> installedPacks = new();

        public HotDropForm()
        {
            Text = "Bedrock Hot-Drop";
            Size = new Size(500, 620);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(12, 12, 18); // Obsidian black
            ForeColor = Color.White;
            TopMost = true;

            comMojangPath = DetectComMojangPath();

            var titleLabel = new Label
            {
                Text = "BEDROCK HOT-DROP",
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 255, 255), // Cyan
                Location = new Point(20, 14),
                AutoSize = true
            };

            topMostCheck = new CheckBox
            {
                Text = "Always on Top",
                Checked = true,
                ForeColor = Color.FromArgb(255, 145, 0), // Orange
                Location = new Point(365, 17),
                AutoSize = true
            };
            topMostCheck.CheckedChanged += (_, _) => TopMost = topMostCheck.Checked;

            // Drag & Drop Zone
            dropZone = new Panel
            {
                Location = new Point(20, 48),
                Size = new Size(444, 125),
                BackColor = Color.FromArgb(22, 18, 36),
                AllowDrop = true,
                Cursor = Cursors.Hand
            };
            dropZone.Paint += DropZone_Paint;
            dropZone.DragEnter += DropZone_DragEnter;
            dropZone.DragLeave += (_, _) => { dropZone.BackColor = Color.FromArgb(22, 18, 36); dropZone.Invalidate(); };
            dropZone.DragDrop += DropZone_DragDrop;
            dropZone.Click += (_, _) => BrowseAndImport();

            var dropHint = new Label
            {
                Text = "Drag & Drop .mcaddon / .mcpack / .zip Here\n(Or Click to Browse — No Minecraft Restart Needed)",
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 255, 255),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                Cursor = Cursors.Hand
            };
            dropHint.DragEnter += DropZone_DragEnter;
            dropHint.DragDrop += DropZone_DragDrop;
            dropHint.Click += (_, _) => BrowseAndImport();
            dropZone.Controls.Add(dropHint);

            pathLabel = new Label
            {
                Text = comMojangPath != null
                    ? $"com.mojang: {comMojangPath}"
                    : "com.mojang not found! Launch Minecraft Bedrock once.",
                Font = new Font("Segoe UI", 7.8F),
                ForeColor = comMojangPath != null ? Color.Silver : Color.OrangeRed,
                Location = new Point(20, 178),
                Size = new Size(444, 26)
            };

            // World Toggler Section
            var worldHeader = new Label
            {
                Text = "QUICK ENABLE / DISABLE PACKS PER WORLD",
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(255, 145, 0),
                Location = new Point(20, 212),
                AutoSize = true
            };

            worldSelector = new ComboBox
            {
                Location = new Point(20, 234),
                Size = new Size(350, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(24, 24, 34),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            worldSelector.SelectedIndexChanged += (_, _) => RefreshCheckedStatesForSelectedWorld();

            refreshBtn = new Button
            {
                Text = "Refresh",
                Location = new Point(378, 233),
                Size = new Size(86, 26),
                BackColor = Color.FromArgb(30, 26, 48),
                ForeColor = Color.FromArgb(0, 255, 255),
                FlatStyle = FlatStyle.Flat
            };
            refreshBtn.FlatAppearance.BorderColor = Color.FromArgb(0, 255, 255);
            refreshBtn.Click += (_, _) => LoadWorldsAndPacks();

            packList = new CheckedListBox
            {
                Location = new Point(20, 268),
                Size = new Size(444, 145),
                BackColor = Color.FromArgb(18, 18, 28),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                CheckOnClick = true,
                Font = new Font("Segoe UI", 9F)
            };

            applyWorldBtn = new Button
            {
                Text = "Apply Pack Selection to World",
                Location = new Point(20, 420),
                Size = new Size(444, 32),
                BackColor = Color.FromArgb(0, 180, 200),
                ForeColor = Color.Black,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };
            applyWorldBtn.FlatAppearance.BorderSize = 0;
            applyWorldBtn.Click += (_, _) => ApplyPacksToWorld();

            logBox = new ListBox
            {
                Location = new Point(20, 462),
                Size = new Size(444, 108),
                BackColor = Color.FromArgb(16, 16, 22),
                ForeColor = Color.FromArgb(0, 255, 255),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.3F)
            };

            Controls.AddRange(new Control[]
            {
                titleLabel, topMostCheck, dropZone, pathLabel,
                worldHeader, worldSelector, refreshBtn, packList, applyWorldBtn, logBox
            });

            if (comMojangPath != null)
            {
                LoadWorldsAndPacks();
                Log("Ready. Drop an add-on above while on the MC main menu.");
            }
            else
            {
                Log("ERROR: Could not locate com.mojang folder.");
            }
        }

        private void DropZone_Paint(object? sender, PaintEventArgs e)
        {
            using var pen = new Pen(Color.FromArgb(0, 255, 255), 2)
            {
                DashStyle = DashStyle.Dash
            };
            e.Graphics.DrawRectangle(pen, 2, 2, dropZone.Width - 5, dropZone.Height - 5);
        }

        private void DropZone_DragEnter(object? sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                dropZone.BackColor = Color.FromArgb(36, 30, 60);
            }
        }

        private void DropZone_DragDrop(object? sender, DragEventArgs e)
        {
            dropZone.BackColor = Color.FromArgb(22, 18, 36);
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
                Log("ERROR: com.mojang path not found.");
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

                // Extract any nested .mcpack / .zip files inside an .mcaddon bundle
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
                    Log($"[+] Installed '{info.Name}' ({info.Type}) -> {subFolder}");
                }
            }
            catch (Exception ex)
            {
                Log($"ERROR: {ex.Message}");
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

                    // Avoid duplicate entries if same UUID exists
                    if (installedPacks.Any(p => p.Uuid.Equals(info.Uuid, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    installedPacks.Add(info);
                    string tag = info.Type == "resources" ? "RP" : "BP";
                    packList.Items.Add($"[{tag}] {info.Name} (v{string.Join(".", info.Version)})");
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

            Log($"Updated '{world.Name}': {bpArray.Count} BP, {rpArray.Count} RP active.");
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

            // 1. Newer Bedrock GDK path (1.21.120+ / 26.x)
            string gdkShared = Path.Combine(appData, "Minecraft Bedrock", "users", "shared", "games", "com.mojang");
            if (Directory.Exists(gdkShared)) return gdkShared;

            // 2. Legacy UWP path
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
