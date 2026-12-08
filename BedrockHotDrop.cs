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
        // Arcade Purple & Glossy Palette (inspired by reference UI)
        private static readonly Color VoidBg = Color.FromArgb(14, 10, 22);
        private static readonly Color PanelOuterPurple = Color.FromArgb(148, 92, 235);
        private static readonly Color PanelInnerPurple = Color.FromArgb(66, 36, 118);
        private static readonly Color PanelDarkWell = Color.FromArgb(38, 19, 72);
        private static readonly Color PanelHighlight = Color.FromArgb(196, 152, 255);
        private static readonly Color TextCream = Color.FromArgb(248, 244, 255);
        private static readonly Color TextMutedPurple = Color.FromArgb(198, 174, 238);
        private static readonly Color InkDark = Color.FromArgb(28, 16, 48);

        private readonly Panel mainCard;
        private readonly Panel dropZone;
        private readonly Label dropHint;
        private readonly Label pathLabel;
        private readonly ComboBox worldSelector;
        private readonly CheckedListBox packList;
        private readonly Button applyWorldBtn;
        private readonly Button refreshBtn;
        private readonly Button selectAllBtn;
        private readonly Button clearAllBtn;
        private readonly ListBox logBox;
        private readonly PillToggleButton topMostToggle;

        private string? comMojangPath;
        private List<WorldEntry> worlds = new();
        private List<PackInfo> installedPacks = new();
        private bool isDragHovering;
        private Point dragOffset;

        public HotDropForm()
        {
            Text = "Bedrock Hot-Drop";
            Size = new Size(512, 676);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = VoidBg;
            ForeColor = TextCream;
            TopMost = true;
            DoubleBuffered = true;

            comMojangPath = DetectComMojangPath();

            // Main Purple Arcade Card
            mainCard = new Panel
            {
                Location = new Point(10, 10),
                Size = new Size(492, 656),
                BackColor = PanelInnerPurple
            };
            mainCard.Paint += MainCard_Paint;
            mainCard.MouseDown += DragWindow_MouseDown;
            mainCard.MouseMove += DragWindow_MouseMove;

            // Header Bar
            var headerPanel = new Panel
            {
                Location = new Point(16, 14),
                Size = new Size(460, 42),
                BackColor = Color.Transparent
            };
            headerPanel.MouseDown += DragWindow_MouseDown;
            headerPanel.MouseMove += DragWindow_MouseMove;

            var titleLabel = new Label
            {
                Text = "BEDROCK HOT-DROP",
                Font = new Font("Segoe UI Black", 13.5F, FontStyle.Bold),
                ForeColor = TextCream,
                BackColor = Color.Transparent,
                Location = new Point(4, 6),
                AutoSize = true
            };
            titleLabel.MouseDown += DragWindow_MouseDown;
            titleLabel.MouseMove += DragWindow_MouseMove;

            topMostToggle = new PillToggleButton
            {
                Text = "PIN",
                Checked = true,
                Location = new Point(316, 6),
                Size = new Size(64, 30)
            };
            topMostToggle.CheckedChanged += (_, _) =>
            {
                TopMost = topMostToggle.Checked;
                Log(TopMost ? "Window pinned Always on Top." : "Window unpinned.");
            };

            var minBtn = CreateCircleActionButton("—", Color.FromArgb(165, 118, 245), InkDark);
            minBtn.Location = new Point(388, 5);
            minBtn.Click += (_, _) => WindowState = FormWindowState.Minimized;

            var closeBtn = CreateCircleActionButton("✕", Color.FromArgb(235, 88, 128), Color.White);
            closeBtn.Location = new Point(424, 5);
            closeBtn.Click += (_, _) => Close();

            headerPanel.Controls.AddRange(new Control[] { titleLabel, topMostToggle, minBtn, closeBtn });

            // Drag & Drop Zone
            dropZone = new Panel
            {
                Location = new Point(22, 64),
                Size = new Size(448, 116),
                BackColor = Color.Transparent,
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

            dropHint = new Label
            {
                Text = "DROP .MCADDON / .MCPACK / .ZIP HERE\nOR CLICK TO BROWSE  •  NO MINECRAFT RESTART NEEDED",
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = TextCream,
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

            // com.mojang status strip
            pathLabel = new Label
            {
                Text = comMojangPath != null
                    ? $"TARGET: {comMojangPath}"
                    : "TARGET NOT FOUND — Launch Minecraft Bedrock once to initialize com.mojang.",
                Font = new Font("Segoe UI", 7.8F, FontStyle.Bold),
                ForeColor = comMojangPath != null ? TextMutedPurple : Color.FromArgb(255, 130, 150),
                BackColor = Color.Transparent,
                Location = new Point(24, 185),
                Size = new Size(444, 24)
            };

            // World Toggler Section Header
            var worldHeader = new Label
            {
                Text = "QUICK ENABLE / DISABLE PACKS PER WORLD",
                Font = new Font("Segoe UI Black", 9.2F, FontStyle.Bold),
                ForeColor = TextCream,
                BackColor = Color.Transparent,
                Location = new Point(24, 214),
                AutoSize = true
            };

            selectAllBtn = CreateGlossyPillButton("ALL", Color.FromArgb(215, 198, 250), Color.FromArgb(162, 135, 226), InkDark, 8.2F);
            selectAllBtn.Location = new Point(342, 211);
            selectAllBtn.Size = new Size(58, 24);
            selectAllBtn.Click += (_, _) => SetAllPacksChecked(true);

            clearAllBtn = CreateGlossyPillButton("NONE", Color.FromArgb(215, 198, 250), Color.FromArgb(162, 135, 226), InkDark, 8.2F);
            clearAllBtn.Location = new Point(406, 211);
            clearAllBtn.Size = new Size(64, 24);
            clearAllBtn.Click += (_, _) => SetAllPacksChecked(false);

            // World Selector + Refresh
            worldSelector = new ComboBox
            {
                Location = new Point(22, 242),
                Size = new Size(352, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = PanelDarkWell,
                ForeColor = TextCream,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.2F, FontStyle.Bold)
            };
            worldSelector.SelectedIndexChanged += (_, _) => RefreshCheckedStatesForSelectedWorld();

            refreshBtn = CreateGlossyPillButton("REFRESH", Color.FromArgb(236, 224, 255), Color.FromArgb(178, 150, 238), InkDark, 8.5F);
            refreshBtn.Location = new Point(382, 241);
            refreshBtn.Size = new Size(88, 29);
            refreshBtn.Click += (_, _) => LoadWorldsAndPacks();

            // Custom-drawn Pack List
            packList = new CheckedListBox
            {
                Location = new Point(22, 278),
                Size = new Size(448, 156),
                BackColor = PanelDarkWell,
                ForeColor = TextCream,
                BorderStyle = BorderStyle.None,
                CheckOnClick = true,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 28,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            packList.DrawItem += PackList_DrawItem;

            // Primary Glossy Apply Button
            applyWorldBtn = CreateGlossyPillButton(
                "APPLY PACK SELECTION TO WORLD",
                Color.FromArgb(255, 232, 130),
                Color.FromArgb(235, 152, 42),
                InkDark,
                9.5F);
            applyWorldBtn.Location = new Point(22, 444);
            applyWorldBtn.Size = new Size(448, 38);
            applyWorldBtn.Click += (_, _) => ApplyPacksToWorld();

            // Activity Log
            logBox = new ListBox
            {
                Location = new Point(22, 492),
                Size = new Size(448, 142),
                BackColor = Color.FromArgb(26, 13, 52),
                ForeColor = TextCream,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 8.4F),
                IntegralHeight = false
            };

            mainCard.Controls.AddRange(new Control[]
            {
                headerPanel, dropZone, pathLabel,
                worldHeader, selectAllBtn, clearAllBtn,
                worldSelector, refreshBtn, packList, applyWorldBtn, logBox
            });

            Controls.Add(mainCard);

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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var outerPen = new Pen(Color.FromArgb(90, 52, 150), 2);
            using var path = CreateRoundedRectPath(new Rectangle(1, 1, Width - 2, Height - 2), 26);
            e.Graphics.DrawPath(outerPen, path);
        }

        private void MainCard_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(1, 1, mainCard.Width - 2, mainCard.Height - 2);
            using var outerPath = CreateRoundedRectPath(rect, 24);

            using var bgBrush = new LinearGradientBrush(
                rect,
                Color.FromArgb(84, 48, 148),
                Color.FromArgb(48, 24, 92),
                LinearGradientMode.Vertical);
            g.FillPath(bgBrush, outerPath);

            using var borderPen = new Pen(PanelOuterPurple, 4);
            g.DrawPath(borderPen, outerPath);

            var innerRect = new Rectangle(6, 6, mainCard.Width - 12, mainCard.Height - 12);
            using var innerPath = CreateRoundedRectPath(innerRect, 20);
            using var innerHighlight = new Pen(Color.FromArgb(120, PanelHighlight), 1.5f);
            g.DrawPath(innerHighlight, innerPath);

            // Recessed dark well around world & log areas
            var wellRect = new Rectangle(16, 206, mainCard.Width - 32, 436);
            using var wellPath = CreateRoundedRectPath(wellRect, 16);
            using var wellBrush = new SolidBrush(Color.FromArgb(115, 28, 14, 56));
            g.FillPath(wellBrush, wellPath);
            using var wellBorder = new Pen(Color.FromArgb(130, PanelOuterPurple), 1.5f);
            g.DrawPath(wellBorder, wellPath);
        }

        private void DropZone_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(2, 2, dropZone.Width - 4, dropZone.Height - 4);
            using var path = CreateRoundedRectPath(rect, 18);

            Color topColor = isDragHovering ? Color.FromArgb(118, 72, 204) : Color.FromArgb(54, 28, 102);
            Color botColor = isDragHovering ? Color.FromArgb(82, 44, 156) : Color.FromArgb(36, 18, 70);

            using var fillBrush = new LinearGradientBrush(rect, topColor, botColor, LinearGradientMode.Vertical);
            g.FillPath(fillBrush, path);

            using var borderPen = new Pen(isDragHovering ? Color.FromArgb(255, 224, 110) : PanelHighlight, 2.5f)
            {
                DashStyle = DashStyle.Dash,
                DashPattern = new[] { 6f, 4f }
            };
            g.DrawPath(borderPen, path);
        }

        private void PackList_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= installedPacks.Count) return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var pack = installedPacks[e.Index];
            bool isChecked = packList.GetItemChecked(e.Index);
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            var rowRect = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + 2, e.Bounds.Width - 8, e.Bounds.Height - 4);
            using var rowPath = CreateRoundedRectPath(rowRect, 10);

            Color rowBg = isChecked
                ? Color.FromArgb(98, 56, 174)
                : isSelected
                    ? Color.FromArgb(66, 38, 118)
                    : Color.FromArgb(44, 23, 82);

            using var rowBrush = new SolidBrush(rowBg);
            g.FillPath(rowBrush, rowPath);

            if (isChecked)
            {
                using var activeBorder = new Pen(Color.FromArgb(196, 152, 255), 1.5f);
                g.DrawPath(activeBorder, rowPath);
            }

            // Pill status indicator on right
            var pillRect = new Rectangle(rowRect.Right - 64, rowRect.Y + 4, 56, rowRect.Height - 8);
            using var pillPath = CreateRoundedRectPath(pillRect, pillRect.Height / 2);
            using var pillBrush = new LinearGradientBrush(
                pillRect,
                isChecked ? Color.FromArgb(165, 245, 165) : Color.FromArgb(140, 122, 175),
                isChecked ? Color.FromArgb(72, 195, 105) : Color.FromArgb(92, 76, 128),
                LinearGradientMode.Vertical);
            g.FillPath(pillBrush, pillPath);

            TextRenderer.DrawText(
                g,
                isChecked ? "ON" : "OFF",
                new Font("Segoe UI Black", 7.5F, FontStyle.Bold),
                pillRect,
                InkDark,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // Pack type badge + name + version
            string typeTag = pack.Type == "resources" ? "[RP]" : "[BP]";
            string labelText = $"{typeTag} {pack.Name} (v{string.Join(".", pack.Version)})";
            var textRect = new Rectangle(rowRect.X + 10, rowRect.Y, rowRect.Width - 80, rowRect.Height);

            TextRenderer.DrawText(
                g,
                labelText,
                new Font("Segoe UI", 8.8F, isChecked ? FontStyle.Bold : FontStyle.Regular),
                textRect,
                isChecked ? TextCream : TextMutedPurple,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private static Button CreateGlossyPillButton(
            string text,
            Color topGloss,
            Color bottomGloss,
            Color foreColor,
            float fontSize)
        {
            var btn = new Button
            {
                Text = text,
                ForeColor = foreColor,
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Black", fontSize, FontStyle.Bold)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.Transparent;
            btn.FlatAppearance.MouseDownBackColor = Color.Transparent;

            btn.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var rect = new Rectangle(1, 1, btn.Width - 2, btn.Height - 2);
                int radius = Math.Max(10, rect.Height / 2);
                using var path = CreateRoundedRectPath(rect, radius);

                using var grad = new LinearGradientBrush(rect, topGloss, bottomGloss, LinearGradientMode.Vertical);
                g.FillPath(grad, path);

                var glossRect = new Rectangle(rect.X + 4, rect.Y + 2, rect.Width - 8, Math.Max(4, rect.Height / 3));
                using var glossPath = CreateRoundedRectPath(glossRect, Math.Max(4, glossRect.Height / 2));
                using var glossBrush = new SolidBrush(Color.FromArgb(115, 255, 255, 255));
                g.FillPath(glossBrush, glossPath);

                using var borderPen = new Pen(Color.FromArgb(140, 255, 255, 255), 1.5f);
                g.DrawPath(borderPen, path);

                TextRenderer.DrawText(
                    g,
                    btn.Text,
                    btn.Font,
                    rect,
                    btn.ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };

            return btn;
        }

        private static Button CreateCircleActionButton(string glyph, Color fillColor, Color foreColor)
        {
            var btn = new Button
            {
                Text = glyph,
                Size = new Size(30, 30),
                ForeColor = foreColor,
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(1, 1, btn.Width - 2, btn.Height - 2);
                using var brush = new SolidBrush(fillColor);
                g.FillEllipse(brush, rect);
                using var pen = new Pen(Color.FromArgb(160, 255, 255, 255), 1.5f);
                g.DrawEllipse(pen, rect);

                TextRenderer.DrawText(
                    g,
                    btn.Text,
                    btn.Font,
                    rect,
                    btn.ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            return btn;
        }

        private sealed class PillToggleButton : Control
        {
            private bool _checked;
            public bool Checked
            {
                get => _checked;
                set
                {
                    if (_checked == value) return;
                    _checked = value;
                    Invalidate();
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }

            public event EventHandler? CheckedChanged;

            public PillToggleButton()
            {
                Cursor = Cursors.Hand;
                DoubleBuffered = true;
                Font = new Font("Segoe UI Black", 7.8F, FontStyle.Bold);
            }

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                Checked = !Checked;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var rect = new Rectangle(1, 1, Width - 2, Height - 2);
                using var trackPath = CreateRoundedRectPath(rect, rect.Height / 2);

                using var trackBrush = new SolidBrush(
                    Checked ? Color.FromArgb(126, 74, 214) : Color.FromArgb(44, 23, 82));
                g.FillPath(trackBrush, trackPath);

                using var borderPen = new Pen(PanelHighlight, 1.5f);
                g.DrawPath(borderPen, trackPath);

                int knobSize = rect.Height - 6;
                int knobX = Checked ? rect.Right - knobSize - 3 : rect.X + 3;
                var knobRect = new Rectangle(knobX, rect.Y + 3, knobSize, knobSize);

                using var knobBrush = new SolidBrush(
                    Checked ? Color.FromArgb(255, 224, 115) : Color.FromArgb(182, 158, 226));
                g.FillEllipse(knobBrush, knobRect);

                var labelRect = Checked
                    ? new Rectangle(rect.X + 5, rect.Y, rect.Width - knobSize - 8, rect.Height)
                    : new Rectangle(rect.X + knobSize + 5, rect.Y, rect.Width - knobSize - 8, rect.Height);

                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    labelRect,
                    TextCream,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private static GraphicsPath CreateRoundedRectPath(Rectangle rect, int radius)
        {
            int d = Math.Max(2, radius * 2);
            d = Math.Min(d, Math.Min(rect.Width, rect.Height));
            var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void DragWindow_MouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                dragOffset = new Point(e.X, e.Y);
        }

        private void DragWindow_MouseMove(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var screenPos = PointToScreen(e.Location);
                Location = new Point(screenPos.X - dragOffset.X, screenPos.Y - dragOffset.Y);
            }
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
