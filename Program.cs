using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace SBBPromptStudioApp;

public static partial class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length >= 1 && args[0] == "--selftest")
        {
            string outDir = args.Length >= 2 ? args[1] : Path.Combine(Path.GetTempPath(), "sbbps_selftest");
            return RunSelfTest(outDir);
        }
        if (args.Length >= 1 && args[0] == "--uitest")
        {
            string outDir = args.Length >= 2 ? args[1] : Path.Combine(Path.GetTempPath(), "sbbps_uitest");
            return RunUiTest(outDir);
        }
        if (args.Length >= 1 && args[0] == "--gridtest")
        {
            string outDir = args.Length >= 2 ? args[1] : Path.Combine(Path.GetTempPath(), "sbbps_gridtest");
            return RunGridTest(outDir);
        }
        if (args.Length >= 3 && args[0] == "--refbatch")
        {
            return RunReferenceBatch(args[1], args[2], args.Length >= 4 ? args[3] : null);
        }
        if (args.Length >= 1 && args[0].StartsWith("--cli-", StringComparison.Ordinal))
        {
            return RunHeadlessCli(args);
        }
        var app = new Application();
        app.Run(new MainWindow());
        return 0;
    }

    private static void PumpUi(int milliseconds)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds)
        };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static Button? FindButtonByContent(DependencyObject root, string content)
    {
        if (root is Button b && (Equals(b.Content as string, content) ||
            b.Content is StackPanel panel && panel.Children.OfType<TextBlock>()
                .Any(label => label.Text.TrimStart('✓', ' ') == content))) return b;
        int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var found = FindButtonByContent(System.Windows.Media.VisualTreeHelper.GetChild(root, i), content);
            if (found != null) return found;
        }
        return null;
    }

    private static void InvokeButton(Window win, string content)
    {
        var btn = FindButtonByContent(win, content) ?? throw new Exception("找不到按钮: " + content);
        btn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        PumpUi(200);
    }

    private static void SaveWindowPng(Window win, string path, int width, int height)
    {
        double oldLeft = win.Left, oldTop = win.Top;
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        try
        {
            // Off-screen windows (-2000) cause WPF composition to cache stale visuals; briefly bring inside screen bounds to force real layout/render.
            win.Left = -40; win.Top = 0;
            win.UpdateLayout();
            PumpUi(80);
            win.UpdateLayout();
            rtb.Render(win);
        }
        finally { win.Left = oldLeft; win.Top = oldTop; }
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    public static int RunUiTest(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var app = new Application();
        var win = new MainWindow();
        app.MainWindow = win;
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Left = -2000; // off-screen so user's desktop is undisturbed
        win.Top = 0;
        win.Show();
        PumpUi(500);

        // Initial copy button -> system clipboard
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c1 = Clipboard.GetText();
        if (!c1.StartsWith("PWB9D.")) throw new Exception("UI Test: initial copy did not set PWB9D clipboard");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_1_initial.png"), 1580, 960);

        // Preset 火柴盒 -> copy -> clipboard changes
        void SelectTemplate(string name)
        {
            bool selected = false;
            win.Dispatcher.InvokeAsync(() =>
            {
                var gallery = win.OwnedWindows.OfType<Window>().Single(w => w.Title == "选择建筑模板");
                gallery.UpdateLayout();
                var tile = FindButtonByContent(gallery, name);
                if (tile == null) { gallery.Close(); return; }
                tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                selected = true;
            }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            InvokeButton(win, (string)GetField<Button>(win, "_galleryButton").Content);
            if (!selected) throw new Exception("找不到模板: " + name);
        }
        SelectTemplate("火柴盒");
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c2 = Clipboard.GetText();
        if (c2 == c1 || !c2.StartsWith("PWB9D.")) throw new Exception("UI Test: preset classic code did not change");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_2_glass.png"), 1580, 960);

        GetField<Slider>(win, "_sldW").Value = 10;
        GetField<Slider>(win, "_sldD").Value = 10;
        var pAfter = GetField<BuildParams>(win, "_params");
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c3 = Clipboard.GetText();
        var furnished = Pwb9Codec.DecodeToCompact(c3);
        if (!furnished.Types.Contains("CoolerPalFoodBox") || !furnished.Types.Contains("BaseCampWorkHard"))
            throw new Exception("UI Test: missing template facilities: " + string.Join(",", furnished.Types));

        // Rotation button
        InvokeButton(win, "旋转视角 90°");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_3_parsed_rotated.png"), 1580, 960);

        // Import code box: paste c2 -> parse & preview -> status should report success
        var txtImport = GetField<TextBox>(win, "_txtImportCode");
        txtImport.Text = c2;
        InvokeButton(win, "解析此码并预览外观");
        var lblStatus = GetField<System.Windows.Controls.TextBlock>(win, "_lblStatus");
        if (!lblStatus.Text.Contains("已成功解析并预览")) throw new Exception("UI Test: import preview failed: " + lblStatus.Text);

        // --- Full official catalog browser UI test ---
        InvokeButton(win, "全量建筑库 (552)");
        var txtSearch = GetField<TextBox>(win, "_txtLibSearch");
        txtSearch.Text = "孵蛋器";
        PumpUi(150);
        var lstLib = GetField<ListBox>(win, "_lstLib");
        if (lstLib.Items.Count < 4) throw new Exception("UI Test: loose search for egg incubators returned too few items: " + lstLib.Items.Count);
        // Explicitly select normal HatchingPalEgg and ElectricHatchingPalEgg rows
        var shownIds = GetField<List<string>>(win, "_libShownIds");
        int iNorm = shownIds.IndexOf("HatchingPalEgg");
        int iElec = shownIds.IndexOf("ElectricHatchingPalEgg");
        if (iNorm < 0 || iElec < 0) throw new Exception("UI Test: expected HatchingPalEgg and ElectricHatchingPalEgg in loose search results");
        lstLib.SelectedItems.Clear();
        lstLib.SelectedItems.Add(lstLib.Items[iNorm]);
        lstLib.SelectedItems.Add(lstLib.Items[iElec]);
        var preCompact = GetField<CompactData?>(win, "_currentCompact")!;
        int beforeAdd = preCompact.Buildings.Count;
        var wallsBefore = new HashSet<string>(preCompact.Buildings.Where(r => { string b = preCompact.Types[(int)r[0]-1]; return Catalog.Data.Items[b].Role is "wall" or "window_wall" or "door_wall"; }).Select(r => $"{r[1]:F0},{r[2]:F0},{r[3]:F0}"));
        InvokeButton(win, "① 加入当前蓝图（自动找空位不重叠）");
        var afterCompact = GetField<CompactData?>(win, "_currentCompact")!;
        if (afterCompact.Buildings.Count != beforeAdd + 2)
            throw new Exception($"UI Test: expected +2 buildings, got {afterCompact.Buildings.Count} from {beforeAdd}");
        var addedIds = afterCompact.Buildings.Select(r => afterCompact.Types[(int)r[0] - 1]).ToList();
        if (!addedIds.Contains("HatchingPalEgg")) throw new Exception("UI Test: HatchingPalEgg not added");

        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c4 = Clipboard.GetText();
        if (!c4.StartsWith("PWB9D.")) throw new Exception("UI Test: copy after adding catalog items failed");
        var decoded4 = Pwb9Codec.DecodeToCompact(c4);
        if (decoded4.Buildings.Count != afterCompact.Buildings.Count) throw new Exception("UI Test: copied manual compact mismatch count");
        // Verify perimeter walls of the underlying house are still closed
        var wallsAfter = new HashSet<string>(decoded4.Buildings.Where(r => { string b = decoded4.Types[(int)r[0]-1]; return Catalog.Data.Items[b].Role is "wall" or "window_wall" or "door_wall"; }).Select(r => $"{r[1]:F0},{r[2]:F0},{r[3]:F0}"));
        if (wallsAfter.Count != wallsBefore.Count || !wallsBefore.IsSubsetOf(wallsAfter))
            throw new Exception("UI Test: original house walls changed after adding catalog items");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_4_library_added.png"), 1580, 960);

        // Rotate & remove selected part via parts list
        var lstParts = GetField<ListBox>(win, "_lstParts");
        lstParts.SelectedIndex = afterCompact.Buildings.Count - 1;
        int beforeRotQ = afterCompact.Buildings.Count;
        win.RotateSelectedPart();
        var rotCompact = GetField<CompactData?>(win, "_currentCompact")!;
        var rotRow = rotCompact.Buildings[beforeRotQ - 1];
        double rotNorm = rotRow[4] * rotRow[4] + rotRow[5] * rotRow[5] + rotRow[6] * rotRow[6] + rotRow[7] * rotRow[7];
        if (Math.Abs(rotNorm - 1.0) > 0.01) throw new Exception("UI Test: rotated quaternion not unit");

        // Category filter: 金属地基 via category + search then standalone new blueprint
        txtSearch.Text = "Metal_foundation";
        PumpUi(100);
        lstLib.SelectedIndex = 0;
        InvokeButton(win, "② 选中件新建独立 / 组合蓝图（替换当前）");
        var singleCompact = GetField<CompactData?>(win, "_currentCompact")!;
        if (singleCompact.Buildings.Count != 1) throw new Exception("UI Test: standalone build should have exactly 1 item");
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c5 = Clipboard.GetText();
        var singleBack = Pwb9Codec.DecodeToCompact(c5);
        if (singleBack.Buildings.Count != 1 || singleBack.Types[0] != "Metal_Foundation")
            throw new Exception("UI Test: standalone Metal_Foundation code mismatch");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_5_standalone_metal_found.png"), 1580, 960);

        // Metal house material test
        var cbMat = GetField<ComboBox>(win, "_cbMaterial");
        SelectTagViaReflection(cbMat, "metal");
        InvokeButton(win, "按左侧参数重建房屋");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_6_metal_house.png"), 1580, 960);

        // Roof dropdown pyramid test: default material (stone) -> switch _cbRoof to pyramid via SelectionChanged
        SelectTagViaReflection(cbMat, "stone");
        var cbRoof = GetField<ComboBox>(win, "_cbRoof");
        cbRoof.SelectedIndex = 0;
        InvokeButton(win, "按左侧参数重建房屋");
        var flatComp = GetField<CompactData?>(win, "_currentCompact")!;
        cbRoof.SelectedIndex = 1; // fires SelectionChanged -> Regenerate()
        PumpUi(100);
        var pyrComp = GetField<CompactData?>(win, "_currentCompact")!;
        double maxRoofZ = pyrComp.Buildings.Where(r => Catalog.Data.Items[pyrComp.Types[(int)r[0] - 1]].Role is "roof" or "pyramid_roof")
            .Select(r => r[3]).DefaultIfEmpty(0).Max();
        var topRoofIds = pyrComp.Buildings.Where(r => Math.Abs(r[3] - maxRoofZ) < 0.01
                && Catalog.Data.Items[pyrComp.Types[(int)r[0] - 1]].Role is "roof" or "pyramid_roof")
            .Select(r => pyrComp.Types[(int)r[0] - 1]).ToList();
        if (topRoofIds.Count == 0 || topRoofIds.Any(b => b != "Stone_PyramidRoof"))
            throw new Exception("UI Test: switching roof dropdown to pyramid did not produce Stone_PyramidRoof; got " + string.Join(",", topRoofIds));
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c6 = Clipboard.GetText();
        var pyrBack = Pwb9Codec.DecodeToCompact(c6);
        if (!pyrBack.Types.Contains("Stone_PyramidRoof"))
            throw new Exception("UI Test: copied pyramid blueprint code missing Stone_PyramidRoof");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_7_pyramid_roof.png"), 1580, 960);
        PreviewRenderer.SavePng(pyrComp, 0, Path.Combine(outDir, "uitest_7_pyramid_direct.png"), 1200, 860);
        PreviewRenderer.SavePng(flatComp, 0, Path.Combine(outDir, "uitest_7_flat_before.png"), 1200, 860);

        InvokeButton(win, "房屋模板生成");
        SelectTemplate("火柴盒");
        GetField<Slider>(win, "_sldFloors").Value = 3;
        GetField<Slider>(win, "_sldFloorH").Value = 2;
        GetField<CheckBox>(win, "_chkStairs").IsChecked = true;
        PumpUi(100);
        var pH2 = (BuildParams)typeof(MainWindow).GetField("_params", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(win)!;
        if (pH2.FloorHeightGrids != 2 || !pH2.Stairs || pH2.Floors != 3 || pH2.W != 5 || pH2.D != 4)
            throw new Exception("UI Test: template floor settings failed");
        var compH2 = GetField<CompactData?>(win, "_currentCompact")!;
        VerifyClosedPerimeter(compH2, pH2);
        VerifyStairLayout(compH2, pH2);

        var sldFH = GetField<Slider>(win, "_sldFloorH");
        sldFH.Value = 3; // fires Regenerate -> 3-grid floor height (975cm)
        PumpUi(100);
        var pH3 = (BuildParams)typeof(MainWindow).GetField("_params", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(win)!;
        var compH3 = GetField<CompactData?>(win, "_currentCompact")!;
        if (pH3.FloorHeightGrids != 3) throw new Exception("UI Test: floor height slider did not apply 3 grids");
        VerifyClosedPerimeter(compH3, pH3);
        VerifyStairLayout(compH3, pH3);
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c7 = Clipboard.GetText();
        if (!c7.StartsWith("PWB9D.") || !compH3.Types.Contains("Stone_stair"))
            throw new Exception("UI Test: copied 3-grid stairs house code invalid or missing Stone_stair");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_8_floor_height_stairs.png"), 1580, 960);
        PreviewRenderer.SavePng(compH3, 0, Path.Combine(outDir, "uitest_8_stairs_cutaway.png"), 1200, 860, ghostRoof: true);
        PreviewRenderer.SavePng(compH3, 0, Path.Combine(outDir, "uitest_8_stairs_solid.png"), 1200, 860);

        // v1.4.0 UI Test: preset paint scheme button -> copy keeps p records
        InvokeButton(win, "红白田园");
        PumpUi(150);
        var paintComp = GetField<CompactData?>(win, "_currentCompact")!;
        if (paintComp.Paints.Count == 0) throw new Exception("UI Test: preset paint scheme did not write Paints");
        // Every painted index must point to an official bIsPaintable item
        foreach (var pe in paintComp.Paints)
        {
            string pbid = paintComp.Types[(int)paintComp.Buildings[pe[0] - 1][0] - 1];
            if (!Catalog.Data.Items[pbid].Paintable) throw new Exception("UI Test: non-paintable item got painted: " + pbid);
        }
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c8 = Clipboard.GetText();
        var back8 = Pwb9Codec.DecodeToCompact(c8);
        if (back8.Paints.Count != paintComp.Paints.Count) throw new Exception("UI Test: copied painted code lost Paints");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_9_painted_house.png"), 1580, 960);
        PreviewRenderer.SavePng(paintComp, 0, Path.Combine(outDir, "uitest_9_painted_preview.png"), 1200, 860);

        // Selected part paint / clear via center parts list
        int paintIdx = paintComp.Buildings.FindIndex(r => !Catalog.Data.Items[paintComp.Types[(int)r[0] - 1]].Paintable);
        if (paintIdx >= 0)
        {
            lstParts.SelectedIndex = paintIdx; // select a non-paintable piece (if any) or fallback below
            int nonPaintableIdx = -1;
            for (int i = 0; i < paintComp.Buildings.Count; i++)
            {
                string bid = paintComp.Types[(int)paintComp.Buildings[i][0] - 1];
                if (!Catalog.Data.Items[bid].Paintable) { nonPaintableIdx = i; break; }
            }
            lstParts.SelectedIndex = nonPaintableIdx >= 0 ? nonPaintableIdx : 0;
            int paintsBefore = paintComp.Paints.Count;
            InvokeButton(win, "涂色");
            if (nonPaintableIdx >= 0 && paintComp.Paints.Count != paintsBefore)
                throw new Exception("UI Test: non-paintable piece was painted by UI button");
            lstParts.SelectedIndex = 0; // foundation is paintable for stone
            InvokeButton(win, "涂色");
        }

        // v1.4.0 UI Test: reference image tab -> built-in sample -> approximate blueprint
        InvokeButton(win, "参考图生成");
        InvokeButton(win, "示例图");
        PumpUi(150);
        InvokeButton(win, "① 分析参考图并生成近似蓝图");
        PumpUi(150);
        var refComp = GetField<CompactData?>(win, "_currentCompact")!;
        if (refComp.Paints.Count == 0) throw new Exception("UI Test: reference generation produced no painted pieces");
        bool hasPyramidRoof = refComp.Buildings.Any(r => Catalog.Data.Items[refComp.Types[(int)r[0] - 1]].Role == "pyramid_roof");
        if (!hasPyramidRoof) throw new Exception($"UI Test: pyramid sample image should generate pyramid roof blueprint. Status={lblStatus.Text}, types={string.Join(",", refComp.Types)}, analysis={GetField<TextBlock>(win, "_lblRefAnalysis").Text}");
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string c9 = Clipboard.GetText();
        if (!c9.StartsWith("PWB9D.")) throw new Exception("UI Test: reference generated code invalid");
        if (GetField<StackPanel>(win, "_panelRef").Visibility != Visibility.Visible || lblStatus.Text.Contains("失败"))
            throw new Exception("UI Test: reference tab must be visible and status non-error after elevation generate: " + lblStatus.Text);
        SaveWindowPng(win, Path.Combine(outDir, "uitest_10_reference_tab.png"), 1580, 960);

        // v1.4.3 UI Test: reference plan view dropdown -> plan reconstruction produces multi-hall painted complex
        var synPlanBmp = ReferenceImageAnalyzer.RenderSyntheticPlanReference();
        typeof(MainWindow).GetField("_refBitmap", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(win, synPlanBmp);
        GetField<Image>(win, "_imgRefThumb").Source = synPlanBmp;
        GetField<TextBox>(win, "_txtRefPath").Text = "合成俯视平面测试图";
        SelectTagViaReflection(GetField<ComboBox>(win, "_cbRefViewMode"), "plan");
        PumpUi(100);
        InvokeButton(win, "① 分析参考图并生成近似蓝图");
        PumpUi(200);
        var planComp = GetField<CompactData?>(win, "_currentCompact")!;
        // Fixed 17×13 synthetic plan with one-grid walls and full paint coverage.
        if (planComp.Buildings.Count != 337 || planComp.Paints.Count != planComp.Buildings.Count)
            throw new Exception($"UI Test: plan mode should generate multi-hall complex with paints, got n={planComp.Buildings.Count} p={planComp.Paints.Count} status={lblStatus.Text}");
        if (!GetField<TextBlock>(win, "_lblRefAnalysis").Text.Contains("俯视平面"))
            throw new Exception("UI Test: reference summary should show plan mode analysis");
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string cPlan = Clipboard.GetText();
        if (!cPlan.StartsWith("PWB9D.")) throw new Exception("UI Test: plan generated code invalid");
        var decodedPlanClip = Pwb9Codec.DecodeToCompact(cPlan);
        if (decodedPlanClip.Buildings.Count != planComp.Buildings.Count || GetField<StackPanel>(win, "_panelRef").Visibility != Visibility.Visible || lblStatus.Text.Contains("失败"))
            throw new Exception($"UI Test: clipboard plan code mismatch or tab hidden: clipB={decodedPlanClip.Buildings.Count} curB={planComp.Buildings.Count} status={lblStatus.Text}");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_10b_reference_plan.png"), 1580, 960);
        SelectTagViaReflection(GetField<ComboBox>(win, "_cbRefViewMode"), "auto");

        // v1.4.0 UI Test: open file auto-extract PWB9D code from prose + multi-code switch
        string txt1 = Path.Combine(outDir, "shared_blueprint_note.txt");
        File.WriteAllText(txt1, "分享给大家一套我涂好色的房子！\n复制下面这串导入 SBB：\n" + c8 + "\n记得点赞收藏～");
        typeof(MainWindow).GetMethod("LoadBlueprintCodeFromFile")!.Invoke(win, new object[] { txt1 });
        PumpUi(150);
        var lblStatusAfterFile = GetField<TextBlock>(win, "_lblStatus");
        if (!lblStatusAfterFile.Text.Contains("自动识别")) throw new Exception("UI Test: file open recognition status wrong: " + lblStatusAfterFile.Text);
        var txtImpAfterFile = GetField<TextBox>(win, "_txtImportCode");
        if (txtImpAfterFile.Text != c8) throw new Exception("UI Test: extracted code from txt file differs from original");

        string txtMulti = Path.Combine(outDir, "two_codes.txt");
        File.WriteAllText(txtMulti, "第一套（涂色）：" + c8 + "\n\n第二套（原色）：" + c2);
        typeof(MainWindow).GetMethod("LoadBlueprintCodeFromFile")!.Invoke(win, new object[] { txtMulti });
        PumpUi(150);
        var cbDet = GetField<ComboBox>(win, "_cbDetectedCodes");
        if (cbDet.Visibility != Visibility.Visible || cbDet.Items.Count != 2)
            throw new Exception("UI Test: multi-code dropdown not shown for 2 codes");
        cbDet.SelectedIndex = 1;
        PumpUi(150);
        if (txtImpAfterFile.Text != c2) throw new Exception("UI Test: switching detected code dropdown did not load 2nd code");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_11_file_open_multicode.png"), 1580, 960);

        // v1.4.2 UI Test: switch style preset -> copy code; load a co-located-overlap blueprint file via UI
        InvokeButton(win, "房屋模板生成");
        foreach (var preset in PlanTemplates.Presets.Values)
        {
            SelectTemplate(preset.Name);
            var current = GetField<CompactData>(win, "_currentCompact");
            var summary = GetField<TextBlock>(win, "_layoutSummary").Text;
            Console.WriteLine(preset.Style + " lines=" + BaseLayout.Lines.Count(current.Types.Contains)
                + " equipment=" + BaseLayout.Equipment.Count(item => current.Types.Contains(item.Id)));
            if (!Generator.Validate(current).Ok || !current.Types.Contains("CoolerPalFoodBox"))
                throw new Exception(preset.Name + " 设施布局失败 " + summary);
            File.WriteAllText(Path.Combine(outDir, preset.Name + ".txt"), Pwb9Codec.EncodeCompact(current));
        }
        SelectTemplate("现代退台玻璃别墅");
        PumpUi(200);
        var modernComp = GetField<CompactData?>(win, "_currentCompact")!;
        if (!modernComp.Types.Contains("Glass_roof") || !modernComp.Types.Contains("Glass_wall"))
            throw new Exception("UI Test: 现代退台玻璃 preset did not generate modern terrace house; status=" + lblStatusAfterFile.Text);
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string cStyleModern = Clipboard.GetText();
        if (!cStyleModern.StartsWith("PWB9D.")) throw new Exception("UI Test: modern style copy code invalid");

        SelectTemplate("环海八庭堡");
        PumpUi(200);
        var quadComp = GetField<CompactData?>(win, "_currentCompact")!;
        if (quadComp.Buildings.Count < 600)
            throw new Exception("UI Test: 环海八庭堡 preset building count too low: " + quadComp.Buildings.Count);
        InvokeButton(win, "生成并复制蓝图码（推荐）");
        string cStyleQuad = Clipboard.GetText();
        if (!cStyleQuad.StartsWith("PWB9D.")) throw new Exception("UI Test: quad platform copy code invalid");
        SaveWindowPng(win, Path.Combine(outDir, "uitest_12_style_quad_platform.png"), 1580, 960);

        // Synthetic SBB code with overlapping co-located pieces + w world transform -> must now pass UI file-open
        var ovC = new CompactData { V = 9, Anchor = 1 };
        ovC.Types.Add("SF_wall"); ovC.Types.Add("SF_roof");
        ovC.Buildings.Add(new double[] { 1, 0, 0, 0, 0, 0, 0, 1 });
        var q90u = BlueprintEditor.YawQuat(90);
        ovC.Buildings.Add(new double[] { 1, 0, 0, 0, q90u[0], q90u[1], q90u[2], q90u[3] });
        ovC.W = new List<double> { 1200, -3400, 500, 0, 0, 0.3827, 0.9239 };
        string ovCode = Pwb9Codec.EncodeCompact(ovC);
        string ovTxt = Path.Combine(outDir, "overlap_co_located.txt");
        File.WriteAllText(ovTxt, ovCode);
        typeof(MainWindow).GetMethod("LoadBlueprintCodeFromFile")!.Invoke(win, new object[] { ovTxt });
        PumpUi(200);
        if (!lblStatusAfterFile.Text.Contains("自动识别"))
            throw new Exception("UI Test: co-located overlap blueprint file failed UI file-open: " + lblStatusAfterFile.Text);

        var result = new
        {
            clipboard_initial_len = c1.Length,
            clipboard_glass_len = c2.Length,
            clipboard_parsed_len = c3.Length,
            clipboard_initial = c1,
            clipboard_glass = c2,
            clipboard_parsed = c3,
            clipboard_added_hatch = c4,
            clipboard_single_metal = c5,
            clipboard_pyramid_stone = c6,
            clipboard_stairs_house = c7,
            clipboard_painted_house = c8,
            clipboard_ref_house = c9,
            clipboard_ref_plan = cPlan,
            clipboard_style_modern = cStyleModern,
            clipboard_style_quad = cStyleQuad,
            template_after = new { pAfter.Material, pAfter.Floors, pAfter.W, pAfter.D }
        };
        File.WriteAllText(Path.Combine(outDir, "uitest_result.json"), JsonSerializer.Serialize(result));
        win.Close();
        Console.WriteLine("UITEST_OK");
        return 0;
    }

    private static void SelectTagViaReflection(ComboBox cb, string tag)
    {
        string[] tags = cb.Tag as string[] ?? Array.Empty<string>();
        int idx = Array.IndexOf(tags, tag);
        cb.SelectedIndex = idx >= 0 ? idx : 0;
    }

    private static T GetField<T>(object obj, string name)
        => (T)obj.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(obj)!;

    public static int RunSelfTest(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var cases = new List<Dictionary<string, object>>();

        void AddCase(string label, BuildParams p)
        {
            var res = Generator.Build(p);
            var (ok, err) = Generator.Validate(res.Compact);
            if (!ok) throw new InvalidOperationException($"[{label}] Validate failed: {err}");
            VerifyClosedPerimeter(res.Compact, p);
            VerifyStairLayout(res.Compact, p);
            string code = Pwb9Codec.EncodeCompact(res.Compact);

            // Round-trip through our C# decoder (which uses .NET DeflateStream: validates RFC1951 stream)
            string json = Pwb9Codec.DecodeCodeToJson(code);
            var back = Pwb9Codec.JsonToCompact(json);
            if (back.Buildings.Count != res.Compact.Buildings.Count) throw new Exception("roundtrip building count mismatch");
            if (back.Types.Count != res.Compact.Types.Count) throw new Exception("roundtrip types count mismatch");
            if (back.Anchor != res.Compact.Anchor) throw new Exception("roundtrip anchor mismatch");
            if (back.Connections.Count != res.Compact.Connections.Count) throw new Exception("roundtrip conn count mismatch");
            if (back.Paints.Count != res.Compact.Paints.Count) throw new Exception("roundtrip paint count mismatch");
            for (int pi = 0; pi < back.Paints.Count; pi++)
                if (back.Paints[pi][0] != res.Compact.Paints[pi][0] || back.Paints[pi][1] != res.Compact.Paints[pi][1])
                    throw new Exception("roundtrip paint record mismatch");
            for (int i = 0; i < back.Buildings.Count; i++)
                for (int k = 0; k < 8; k++)
                    if (Math.Abs(back.Buildings[i][k] - res.Compact.Buildings[i][k]) > 1e-6)
                        throw new Exception($"roundtrip building {i} field {k} mismatch");

            cases.Add(new Dictionary<string, object>
            {
                ["label"] = label,
                ["name"] = p.Name,
                ["code"] = code,
                ["buildings"] = res.BuildingCount,
                ["w"] = p.W,
                ["d"] = p.D,
                ["floors"] = p.Floors,
            });
        }

        foreach (var pr in Catalog.Data.Presets)
        {
            AddCase("preset_" + pr.Label, new BuildParams
            {
                Name = pr.Label, W = pr.W, D = pr.D, Floors = pr.Floors, Material = pr.Material,
                FloorHeightGrids = 1, Stairs = false,
                Roof = pr.Roof, Windows = pr.Windows, FenceTerrace = pr.FenceTerrace, Palbox = pr.Palbox
            });
        }

        string[] prompts =
        {
            "5x4 两层石屋 带窗 露台围栏 帕鲁终端",
            "3*3 一层玻璃小木屋 尖顶",
            "4×5 三层古代遗迹 后门 无窗 平顶",
            "6x2 科幻基地 右门 金字塔顶 栏杆",
            "10x10 八层古石宫殿 窗户 围栏",
            "1x1 一层石头小屋 帕鲁盒",
            "7 by 3 wooden cabin 2-story with window terrace",
        };
        int idx = 0;
        foreach (var prompt in prompts)
        {
            var p = BuildParams.Merge(new BuildParams(), BuildParams.ParsePrompt(prompt));
            AddCase($"prompt_{idx++}", p);
        }

        // Full official catalog: generate standalone blueprint for EVERY item and roundtrip encode/decode
        int totalItems = Catalog.Data.Items.Count;
        if (totalItems != 552) throw new Exception($"Expected 552 catalog items, got {totalItems}");
        var allSingles = new List<Dictionary<string, object>>();
        foreach (var kv in Catalog.Data.Items)
        {
            var sc = BlueprintEditor.BuildFromIds(new[] { kv.Key });
            var (sok, serr) = Generator.Validate(sc);
            if (!sok) throw new Exception($"Standalone validate failed for {kv.Key}: {serr}");
            string scode = Pwb9Codec.EncodeCompact(sc);
            var sback = Pwb9Codec.DecodeToCompact(scode);
            if (sback.Buildings.Count != 1) throw new Exception($"Standalone roundtrip count mismatch {kv.Key}");
            allSingles.Add(new Dictionary<string, object> { ["id"] = kv.Key, ["code"] = scode });
        }
        File.WriteAllText(Path.Combine(outDir, "all_single_codes.json"), JsonSerializer.Serialize(allSingles));

        // Metal house closed perimeter test
        var metalP = new BuildParams { Name = "金属住宅测试", W = 4, D = 3, Floors = 2, Material = "metal", Roof = "pyramid", Windows = true, FenceTerrace = true, Anchor = "front_left" };
        AddCase("metal_house_closed", metalP);

        // Pyramid roof must use real PyramidRoof BuildObjectIds for EVERY material (never silently fall back to flat)
        var expectedPyramid = new Dictionary<string, string>
        {
            ["wood"] = "Wooden_PyramidRoof",
            ["stone"] = "Stone_PyramidRoof",
            ["metal"] = "Iron_PyramidRoof",
            ["glass"] = "Glass_PyramidRoof",
            ["ancient"] = "Ancient_PyramidRoof",
            ["japanese"] = "JapaneseStyle_PyramidRoof",
            ["sf"] = "SF_PyramidRoof",
        };
        foreach (var (mat, expPyr) in expectedPyramid)
        {
            var pp = new BuildParams { Name = mat + " 尖顶测试", W = 4, D = 3, Floors = 2, Material = mat, FloorHeightGrids = 3, Stairs = true, Roof = "pyramid", Windows = true, FenceTerrace = false };
            var pr = Generator.Build(pp);
            double topZ = pp.Floors * pp.FloorHeightGrids * Generator.FLOOR_H;
            var topPieces = pr.Compact.Buildings.Where(r => Math.Abs(r[3] - topZ) < 0.01 && Catalog.Data.Items[pr.Compact.Types[(int)r[0] - 1]].Role == "pyramid_roof").ToList();
            if (topPieces.Count != pp.W * pp.D) throw new Exception($"Pyramid test {mat}: expected {pp.W * pp.D} top pieces, got {topPieces.Count}");
            foreach (var r in topPieces)
            {
                string bid = pr.Compact.Types[(int)r[0] - 1];
                if (bid != expPyr) throw new Exception($"Pyramid test {mat}: expected {expPyr}, got {bid}");
            }
            AddCase("pyramid_" + mat, pp);
            PreviewRenderer.SavePng(pr.Compact, 0, Path.Combine(outDir, $"preview_pyramid_{mat}.png"), 1000, 760);
        }

        // Floor height & two-lane stair configurations across sizes and grid heights
        var stairCfgs = new (string label, int w, int d, int floors, int fhg, string mat)[]
        {
            ("stairs_stone_default3_5x4", 5, 4, 3, 3, "stone"),
            ("stairs_wood_n2_4x4", 4, 4, 3, 2, "wood"),
            ("stairs_stone_n1_4x3", 4, 3, 3, 1, "stone"),
            ("stairs_metal_n4_6x4", 6, 4, 2, 4, "metal"),
            ("stairs_sf_n2_5x2", 5, 2, 3, 2, "sf"),
        };
        foreach (var scfg in stairCfgs)
        {
            var sp = new BuildParams { Name = scfg.label, W = scfg.w, D = scfg.d, Floors = scfg.floors, FloorHeightGrids = scfg.fhg, Stairs = true, Material = scfg.mat, Roof = "flat", Windows = true };
            AddCase(scfg.label, sp);
            var builtS = Generator.Build(sp);
            PreviewRenderer.SavePng(builtS.Compact, 0, Path.Combine(outDir, $"preview_{scfg.label}.png"), 1200, 860);
            PreviewRenderer.SavePng(builtS.Compact, 0, Path.Combine(outDir, $"cutaway_{scfg.label}.png"), 1200, 860, ghostRoof: true);
        }

        // Manual assembly on top of generated house: add hatchery, ranch, factory, desk, rotate, remove, re-anchor
        var houseP = new BuildParams { Name = "综合基地", W = 4, D = 3, Floors = 2, Material = "stone", Roof = "flat", Windows = true, FenceTerrace = false, Anchor = "front_left" };
        var baseRes = Generator.Build(houseP);
        var mc = baseRes.Compact;
        string[] extraIds = { "HatchingPalEgg", "BreedFarm", "SphereFactory_Black_02", "TableSquare_Wood", "ElectricGenerator" };
        foreach (var eid in extraIds)
        {
            var (lx, ly) = BlueprintEditor.FindFreeSpot(mc, eid, 0);
            BlueprintEditor.AddItem(mc, eid, lx, ly, 0, 0);
        }
        if (mc.Buildings.Count != baseRes.BuildingCount + extraIds.Length) throw new Exception("Manual assembly count wrong");
        BlueprintEditor.RotateItem(mc, mc.Buildings.Count, 90);
        BlueprintEditor.RemoveItem(mc, 2); // remove a wall to test connection index remap
        var (mok, merr) = Generator.Validate(mc);
        if (!mok) throw new Exception("After remove validate failed: " + merr);
        BlueprintEditor.SetAnchorAndRebase(mc, mc.Buildings.Count); // last piece as anchor at 0,0,0
        var lastRow = mc.Buildings[mc.Anchor - 1];
        if (Math.Abs(lastRow[1]) > 1e-6 || Math.Abs(lastRow[2]) > 1e-6 || Math.Abs(lastRow[3]) > 1e-6)
            throw new Exception("Rebased anchor is not at (0,0,0)");
        (bool ok2, string? err2) = Generator.Validate(mc);
        if (!ok2) throw new Exception("Final manual compact invalid: " + err2);
        string mCode = Pwb9Codec.EncodeCompact(mc);
        cases.Add(new Dictionary<string, object> { ["label"] = "manual_combined_base", ["name"] = "综合基地", ["code"] = mCode, ["buildings"] = mc.Buildings.Count, ["w"] = houseP.W, ["d"] = houseP.D, ["floors"] = houseP.Floors });

        string[] namedStandalones = { "PalBoxV2", "HatchingPalEgg", "BreedFarm", "SphereFactory_Black_02", "Metal_foundation" };
        foreach (var sid in namedStandalones)
        {
            var sc = BlueprintEditor.BuildFromIds(new[] { sid });
            cases.Add(new Dictionary<string, object> { ["label"] = "single_" + sid, ["name"] = sid, ["code"] = Pwb9Codec.EncodeCompact(sc), ["buildings"] = 1, ["w"] = 1, ["d"] = 1, ["floors"] = 1 });
        }
        var packIds = new[] { "PalBoxV2", "HatchingPalEgg", "BreedFarm", "SphereFactory_Black_02", "Factory_Hard_02", "BlastFurnace", "ItemChest", "TableSquare_Wood" };
        var packC = BlueprintEditor.BuildFromIds(packIds);
        var (pok, perr) = Generator.Validate(packC);
        if (!pok) throw new Exception("Pack blueprint invalid: " + perr);
        cases.Add(new Dictionary<string, object> { ["label"] = "facility_pack_8", ["name"] = "基地设施八件套", ["code"] = Pwb9Codec.EncodeCompact(packC), ["buildings"] = packC.Buildings.Count, ["w"] = 6, ["d"] = 2, ["floors"] = 1 });
        PreviewRenderer.SavePng(packC, 0, Path.Combine(outDir, "preview_facility_pack8.png"), 1200, 860);
        PreviewRenderer.SavePng(mc, 0, Path.Combine(outDir, "preview_manual_combined.png"), 1200, 860);

        // ==================== v1.4.0 Paint & Reference & Extractor self-tests ====================
        // 1. Official paintable catalog invariants: exactly 151 true, Storage 30 all true, Japanese 0 true
        int paintableTotal = Catalog.Data.Items.Values.Count(v => v.Paintable);
        if (paintableTotal != 151) throw new Exception($"Expected 151 official paintable items, got {paintableTotal}");
        var storageItems = Catalog.Data.Items.Where(kv => kv.Value.CatZh == "收纳").ToList();
        if (storageItems.Count != 30 || storageItems.Any(kv => !kv.Value.Paintable))
            throw new Exception("Expected all 30 Storage items to be officially paintable");

        // 2. Paint prompt parsing (红墙蓝顶 / 粉色小房子 / 关闭涂色)
        var pPrompt1 = PaintHelper.ParsePrompt("5x4 两层石屋 红墙蓝顶");
        if (!pPrompt1.TryGetValue("wall_color24", out var wp1) || Convert.ToInt32(wp1) != 0xE33B35
            || !pPrompt1.TryGetValue("roof_color24", out var rp1) || Convert.ToInt32(rp1) != 0x2F63D8)
            throw new Exception("Paint prompt 红墙蓝顶 parse failed: " + string.Join(",", pPrompt1.Select(kv => kv.Key + "=" + kv.Value)));
        var pPrompt2 = PaintHelper.ParsePrompt("粉色小房子");
        if (!pPrompt2.TryGetValue("wall_color24", out var wp2) || Convert.ToInt32(wp2) != 0xF5A6C8)
            throw new Exception("Paint prompt 粉色小房子 failed");

        // 3. Four painted blueprint cases (all native-decodable, with p records only on Paintable items)
        void AddPaintedCase(string label, BuildParams p, HousePaintScheme scheme)
        {
            var res = Generator.Build(p);
            var (pcnt, _) = PaintHelper.ApplyScheme(res.Compact, scheme);
            if (pcnt == 0 || res.Compact.Paints.Count != pcnt) throw new Exception($"{label}: expected {pcnt} painted pieces, got {res.Compact.Paints.Count}");
            foreach (var pe in res.Compact.Paints)
            {
                string bid = res.Compact.Types[(int)res.Compact.Buildings[pe[0] - 1][0] - 1];
                if (!Catalog.Data.Items[bid].Paintable) throw new Exception($"{label}: painted non-paintable item {bid}");
            }
            AddCase(label, p);
            // Overwrite the case entry with the painted compact code (AddCase built unpainted)
            string paintedCode = Pwb9Codec.EncodeCompact(res.Compact);
            var entry = cases.Last(c => (string)c["label"] == label);
            entry["code"] = paintedCode;
            entry["buildings"] = res.Compact.Buildings.Count;
            entry["painted"] = res.Compact.Paints.Count;
            PreviewRenderer.SavePng(res.Compact, 0, Path.Combine(outDir, $"preview_{label}.png"), 1200, 860);
        }

        var rwScheme = PaintHelper.PresetSchemes[0].Scheme.Clone(); // 红白田园
        AddPaintedCase("paint_redwhite_stone_5x4", new BuildParams { Name = "红白田园石宅", W = 5, D = 4, Floors = 2, FloorHeightGrids = 3, Stairs = true, Material = "stone", Roof = "flat", Windows = true }, rwScheme);
        AddPaintedCase("paint_bluewall_goldroof_wood", new BuildParams { Name = "蓝墙金顶木屋", W = 4, D = 4, Floors = 2, FloorHeightGrids = 2, Stairs = true, Material = "wood", Roof = "pyramid", Windows = true },
            new HousePaintScheme { Enabled = true, WallColor24 = 0x2F63D8, RoofColor24 = 0xE9C42C });

        // Japanese walls are NOT paintable -> walls remain unpainted, only storage items painted
        var jpP = new BuildParams { Name = "和风不可涂墙验证", W = 4, D = 3, Floors = 2, FloorHeightGrids = 2, Stairs = true, Material = "japanese", Roof = "flat", Windows = true };
        var jpCompact = Generator.Build(jpP).Compact;
        PaintHelper.ApplyScheme(jpCompact, new HousePaintScheme { Enabled = true, WallColor24 = 0xE33B35, RoofColor24 = 0x2F63D8 });
        if (jpCompact.Paints.Count != 0) throw new Exception("Japanese material walls/roofs must NOT receive paint (bIsPaintable=false)");

        // Storage showcase: all 30 storage items arranged on grid, each painted a palette color
        var storageIds = storageItems.OrderBy(kv => kv.Value.SortId).Select(kv => kv.Key).ToList();
        var storageC = new CompactData { V = 9, Anchor = 1 };
        for (int i = 0; i < storageIds.Count; i++)
        {
            int gx = i % 6, gy = i / 6;
            BlueprintEditor.AddItem(storageC, storageIds[i], gx * 500, gy * 500, 0, 0);
            int col = PaintHelper.ParseHexColor(PaintHelper.PaletteSwatches[i % PaintHelper.PaletteSwatches.Length].Hex);
            PaintHelper.SetPaint(storageC, i + 1, col);
        }
        if (storageC.Paints.Count != 30) throw new Exception("Storage showcase should have 30 painted pieces");
        // Refusing to paint non-paintable item via SetPaint (on a separate test compact so showcase stays pure 30)
        var nonPCompact = BlueprintEditor.BuildFromIds(new[] { "JapaneseStyle_wall" });
        if (PaintHelper.SetPaint(nonPCompact, 1, 0xFF0000, true)) throw new Exception("SetPaint must refuse non-paintable JapaneseStyle_wall");
        // RemoveItem paint index remapping test on dedicated 3-item compact
        var remapC = new CompactData { V = 9, Anchor = 1 };
        string s0 = storageIds[0], s1 = storageIds[1], s2 = storageIds[2];
        BlueprintEditor.AddItem(remapC, s0, 0, 0, 0, 0);
        BlueprintEditor.AddItem(remapC, s1, 500, 0, 0, 0);
        BlueprintEditor.AddItem(remapC, s2, 1000, 0, 0, 0);
        PaintHelper.SetPaint(remapC, 1, 0x111111);
        PaintHelper.SetPaint(remapC, 2, 0x222222);
        PaintHelper.SetPaint(remapC, 3, 0x333333);
        BlueprintEditor.RemoveItem(remapC, 1); // remove #1 -> old #2 becomes #1 with 0x222222, old #3 becomes #2 with 0x333333
        if (remapC.Paints.Count != 2 || PaintHelper.GetPaint24(remapC, 1) != 0x222222 || PaintHelper.GetPaint24(remapC, 2) != 0x333333)
            throw new Exception("RemoveItem paint remap failed");

        var (svOk, svErr) = Generator.Validate(storageC);
        if (!svOk) throw new Exception("Storage showcase validate failed: " + svErr);
        string storageCode = Pwb9Codec.EncodeCompact(storageC);
        cases.Add(new Dictionary<string, object> { ["label"] = "paint_storage_showcase30", ["name"] = "30件收纳全涂色展示", ["code"] = storageCode, ["buildings"] = storageC.Buildings.Count, ["painted"] = 30, ["w"] = 6, ["d"] = 5, ["floors"] = 1 });
        PreviewRenderer.SavePng(storageC, 0, Path.Combine(outDir, "preview_paint_storage_showcase30.png"), 1200, 860);

        // 4. BlueprintCodeExtractor unit tests (prose, multi-code, JSON, corrupt rejection, files, library index)
        string rwCode = (string)cases.First(c => (string)c["label"] == "paint_redwhite_stone_5x4")["code"];
        string glassCode = (string)cases.First(c => (string)c["label"] == "preset_玻璃洋房")["code"];
        string prose = "分享：红白田园小屋蓝图\n" + rwCode + "\n希望大家喜欢";
        var ex1 = BlueprintCodeExtractor.ExtractFromText(prose);
        if (ex1.Count != 1 || ex1[0].Code != rwCode || ex1[0].Compact.Paints.Count == 0)
            throw new Exception("Extractor failed to pull exact painted code from prose");
        var exMulti = BlueprintCodeExtractor.ExtractFromText("甲：" + rwCode + "\n乙：" + glassCode);
        if (exMulti.Count != 2 || exMulti[0].Code != rwCode || exMulti[1].Code != glassCode)
            throw new Exception("Extractor multi-code extraction failed");
        string badCode = rwCode[..(rwCode.Length - 12)]; // truncated -> CRC/deflate must fail
        if (BlueprintCodeExtractor.ExtractFromText("损坏码：" + badCode).Count != 0)
            throw new Exception("Extractor accepted truncated/corrupted blueprint code");
        string sbbRecPath = Path.Combine(outDir, "SBB_Blueprint_test.json");
        File.WriteAllText(sbbRecPath, "{\"schema_version\":1,\"blueprint_code\":" + JsonSerializer.Serialize(rwCode) + "}");
        if (BlueprintCodeExtractor.ExtractFromFile(sbbRecPath).Count != 1) throw new Exception("Extractor SBB record JSON failed");
        string compactJsonPath = Path.Combine(outDir, "raw_compact.json");
        File.WriteAllText(compactJsonPath, Pwb9Codec.CompactToJson(BlueprintEditor.BuildFromIds(new[] { "ItemChest" })));
        var exJson = BlueprintCodeExtractor.ExtractFromFile(compactJsonPath);
        if (exJson.Count != 1 || exJson[0].Compact.Buildings.Count != 1) throw new Exception("Extractor raw compact JSON failed");
        string fakeIdxDir = Path.Combine(outDir, "idx_test_lib");
        Directory.CreateDirectory(fakeIdxDir);
        string recFileName = "SBB_Blueprint_idxrec.json";
        File.WriteAllText(Path.Combine(fakeIdxDir, recFileName), "{\"blueprint_code\":" + JsonSerializer.Serialize(rwCode) + "}");
        string idxFile = Path.Combine(fakeIdxDir, "SimpleBuildingBlueprints.library.json");
        File.WriteAllText(idxFile, "{\"schema_version\":1,\"entries\":[{\"name\":\"红白库内\",\"record_file\":\"" + recFileName + "\"}]}");
        var exIdx = BlueprintCodeExtractor.ExtractFromFile(idxFile);
        if (exIdx.Count != 1 || exIdx[0].Code != rwCode) throw new Exception("Extractor library index record_file resolution failed");

        // 5. Reference image analyzer deterministic tests on synthetic houses
        var synA = ReferenceImageAnalyzer.RenderSyntheticReference(
            System.Windows.Media.Color.FromRgb(0xE8, 0x3A, 0x32), System.Windows.Media.Color.FromRgb(0x2F, 0x63, 0xD8),
            System.Windows.Media.Color.FromRgb(0x9E, 0xC8, 0x90), true, 2);
        var anA = ReferenceImageAnalyzer.Analyze(synA);
        void AssertColorClose(string label, int actual, System.Windows.Media.Color expected, int tol)
        {
            var ac = PaintHelper.Color24ToColor(actual);
            if (Math.Abs(ac.R - expected.R) > tol || Math.Abs(ac.G - expected.G) > tol || Math.Abs(ac.B - expected.B) > tol)
                throw new Exception($"{label}: color mismatch actual #{ac.R:X2}{ac.G:X2}{ac.B:X2} expected #{expected.R:X2}{expected.G:X2}{expected.B:X2}");
        }
        AssertColorClose("synA wall", anA.WallColor24, System.Windows.Media.Color.FromRgb(0xE8, 0x3A, 0x32), 22);
        AssertColorClose("synA roof", anA.RoofColor24, System.Windows.Media.Color.FromRgb(0x2F, 0x63, 0xD8), 35);
        if (anA.SuggestedRoof != "pyramid") throw new Exception($"synA expected pyramid roof, got {anA.SuggestedRoof} (peakRise={anA.PeakRiseRatio:F3})");
        var bpA = anA.ToBuildParams("合成红墙蓝顶参考图");
        var resA = Generator.Build(bpA);
        PaintHelper.ApplyScheme(resA.Compact, anA.ToPaintScheme());
        if (resA.Compact.Paints.Count == 0) throw new Exception("Reference-generated compact had 0 painted pieces");
        string refACode = Pwb9Codec.EncodeCompact(resA.Compact);
        cases.Add(new Dictionary<string, object> { ["label"] = "refgen_synA_redblue_pyramid", ["name"] = "参考图合成A近似", ["code"] = refACode, ["buildings"] = resA.Compact.Buildings.Count, ["painted"] = resA.Compact.Paints.Count, ["w"] = bpA.W, ["d"] = bpA.D, ["floors"] = bpA.Floors });

        var synB = ReferenceImageAnalyzer.RenderSyntheticReference(
            System.Windows.Media.Color.FromRgb(0xF2, 0xE4, 0xC9), System.Windows.Media.Color.FromRgb(0xB8, 0x3B, 0x32),
            System.Windows.Media.Color.FromRgb(0xA8, 0xD8, 0xB0), false, 2);
        var anB = ReferenceImageAnalyzer.Analyze(synB);
        if (anB.SuggestedRoof != "flat") throw new Exception($"synB expected flat roof, got {anB.SuggestedRoof} (peakRise={anB.PeakRiseRatio:F3})");
        AssertColorClose("synB wall", anB.WallColor24, System.Windows.Media.Color.FromRgb(0xF2, 0xE4, 0xC9), 25);
        AssertColorClose("synB roof", anB.RoofColor24, System.Windows.Media.Color.FromRgb(0xB8, 0x3B, 0x32), 35);
        var bpB = anB.ToBuildParams("内置奶油墙红顶小屋");
        var resB = Generator.Build(bpB);
        PaintHelper.ApplyScheme(resB.Compact, anB.ToPaintScheme());
        string refBCode = Pwb9Codec.EncodeCompact(resB.Compact);
        cases.Add(new Dictionary<string, object> { ["label"] = "refgen_synB_cream_red", ["name"] = "参考图合成B近似", ["code"] = refBCode, ["buildings"] = resB.Compact.Buildings.Count, ["painted"] = resB.Compact.Paints.Count, ["w"] = bpB.W, ["d"] = bpB.D, ["floors"] = bpB.Floors });

        // Save synthetic reference PNGs and side-by-side comparison images for deliverables
        void SaveBitmapSourcePng(BitmapSource bmp, string path)
        {
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
        }
        SaveBitmapSourcePng(synA, Path.Combine(outDir, "ref_sample_A.png"));
        SaveBitmapSourcePng(synB, Path.Combine(outDir, "ref_sample_B.png"));
        SaveReferenceComparisonPng(synA, resA.Compact, Path.Combine(outDir, "ref_sample_A_compare.png"));
        SaveReferenceComparisonPng(synB, resB.Compact, Path.Combine(outDir, "ref_sample_B_compare.png"));

        // v1.4.3 Reference plan mode: multi-courtyard reconstruction from top-down layout image
        var synPlan = ReferenceImageAnalyzer.RenderSyntheticPlanReference();
        var planOutcome = ReferenceImageAnalyzer.GenerateApproximate(synPlan, "合成俯视宫殿平面", viewMode: "plan");
        var anP = planOutcome.Analysis;
        var resP = planOutcome.Result;
        var bpP = planOutcome.Params;
        if (anP.ViewMode != "plan" || anP.PlanBuilt == null || anP.PlanWater == null || anP.PlanAccent == null)
            throw new Exception("Plan mode reference was not classified/built as plan");
        var wallC = PaintHelper.Color24ToColor(anP.WallColor24);
        var roofC = PaintHelper.Color24ToColor(anP.RoofColor24);
        double wallLum = wallC.R * 0.299 + wallC.G * 0.587 + wallC.B * 0.114;
        if (wallLum < 195) throw new Exception($"Plan wall color expected bright white walls, got {PaintHelper.ToHex(anP.WallColor24)}");
        if (roofC.B - roofC.R > 18) throw new Exception($"Plan roof color must not be pool blue, got {PaintHelper.ToHex(anP.RoofColor24)}");
        bool leftBuilt = false, rightBuilt = false, courtyardOpen = false;
        int gwP = anP.PlanWidth, gdP = anP.PlanDepth;
        for (int i = 0; i < gwP; i++)
            for (int j = 0; j < gdP; j++)
            {
                if (i < gwP * 0.3 && anP.PlanBuilt[i, j]) leftBuilt = true;
                if (i > gwP * 0.7 && anP.PlanBuilt[i, j]) rightBuilt = true;
            }
        // Interior courtyard holes inside left/right wing blocks should remain unbuilt open space
        for (int i = 3; i < gwP - 3; i++)
            for (int j = 2; j < gdP - 3; j++)
                if (!anP.PlanBuilt[i, j] && !anP.PlanWater[i, j] && anP.PlanBuilt[i - 1, j] && anP.PlanBuilt[i + 1, j])
                    courtyardOpen = true;
        if (!leftBuilt || !rightBuilt || !courtyardOpen)
            throw new Exception($"Plan segmentation failed: left={leftBuilt} right={rightBuilt} courtyardOpen={courtyardOpen}");
        bool anyWaterBuilt = false;
        for (int i = 0; i < gwP; i++) for (int j = 0; j < gdP; j++) if (anP.PlanWater[i, j] && anP.PlanBuilt[i, j]) anyWaterBuilt = true;
        if (anyWaterBuilt) throw new Exception("Water cells must not overlap built hall cells");
        if (ReferenceImageAnalyzer.Analyze(synPlan, "auto").ViewMode != "plan")
            throw new Exception("彩色平面图被误判为立面");
        var occupied = new HashSet<(int x,int y)>();
        for (int x=0; x<gwP; x++)
        for (int y=0; y<gdP; y++)
            if (anP.PlanBuilt[x,y] || anP.PlanWater[x,y] || anP.PlanAccent![x,y]) occupied.Add((x,y));
        var origin = occupied.OrderBy(p=>p.y).ThenBy(p=>p.x).First();
        var actual = resP.Compact.Buildings.Where(row=>Catalog.Data.Items[resP.Compact.Types[(int)row[0]-1]].Role=="foundation")
            .Select(row=>((int)row[1]/400+origin.x,(int)row[2]/400+origin.y));
        if (!occupied.SetEquals(actual) || bpP.W != gwP || bpP.D != gdP)
            throw new Exception("平面图地基或尺寸与识别网格不符");
        if (Convert.ToInt32(PaintHelper.ParsePrompt("蓝墙金顶")["roof_color24"]) != 0xE9C42C ||
            PaintHelper.ParsePrompt("金属金字塔").ContainsKey("roof_color24"))
            throw new Exception("金顶颜色解析异常");
        if (resP.Compact.Paints.Count < 100 || resP.BuildingCount < occupied.Count)
            throw new Exception($"Plan build too sparse: n={resP.BuildingCount} paints={resP.Compact.Paints.Count}");
        if (!Generator.Validate(resP.Compact).Ok) throw new Exception("Plan compact failed Validate");
        string refPCode = Pwb9Codec.EncodeCompact(resP.Compact);
        cases.Add(new Dictionary<string, object> { ["label"] = "refgen_plan_courtyard", ["name"] = "参考图俯视平面重建", ["code"] = refPCode, ["buildings"] = resP.Compact.Buildings.Count, ["painted"] = resP.Compact.Paints.Count, ["w"] = gwP, ["d"] = gdP, ["floors"] = bpP.Floors });
        SaveBitmapSourcePng(synPlan, Path.Combine(outDir, "ref_plan_synthetic.png"));
        SaveReferenceComparisonPng(synPlan, resP.Compact, Path.Combine(outDir, "ref_plan_synthetic_compare.png"), anP);

        // Test library writer in isolated fake directory
        string fakeLib = Path.Combine(outDir, "fake_sbb_lib");
        if (Directory.Exists(fakeLib)) Directory.Delete(fakeLib, true);
        Directory.CreateDirectory(fakeLib);
        var libEntries = new List<string>();
        foreach (var c in cases.Take(4))
        {
            string code = c["code"] as string ?? "";
            string name = c["name"] as string ?? "测试";
            string recPath = LibraryWriter.SaveToSbbLibrary(name, code, "桌面测试分类", fakeLib);
            libEntries.Add(recPath);
        }
        string indexPath = Path.Combine(fakeLib, "SimpleBuildingBlueprints.library.json");
        if (!File.Exists(indexPath + ".bak")) throw new Exception("Expected .bak rotation after multiple writes");
        string idxContent = File.ReadAllText(indexPath);
        using (var doc = JsonDocument.Parse(idxContent))
        {
            if (doc.RootElement.GetProperty("entries").GetArrayLength() != 4)
                throw new Exception("Expected 4 entries in fake library index");
        }

        // ==================== v1.4.2 SBB compatibility & style template tests ====================
        // 1. Co-located/overlapping pieces, non-unit-ish quats, scale row, anchor world transform w, external supports x, extra s field
        {
            var lc = new CompactData { V = 9, Anchor = 1 };
            int tWall = 1, tRoof = 2, tFound = 3;
            lc.Types.Add("SF_wall");
            lc.Types.Add("SF_roof");
            lc.Types.Add("Ancient_foundation");
            double[] q90 = BlueprintEditor.YawQuat(90);
            lc.Buildings.Add(new double[] { tWall, 0, 0, 0, 0, 0, 0, 1 });
            lc.Buildings.Add(new double[] { tWall, 0, 0, 0, q90[0], q90[1], q90[2], q90[3] }); // exact same position, different yaw
            var scaled = new double[11];
            scaled[0] = tRoof; scaled[1] = 400; scaled[2] = 0; scaled[3] = 325; scaled[7] = 1;
            scaled[8] = 1.5; scaled[9] = 0.5; scaled[10] = 1.0; // optional scale sx,sy,sz
            lc.Buildings.Add(scaled);
            lc.Types.Add("Glass_wall"); // 4th type as external support target
            int tExt = 4;
            lc.W = new List<double> { -571050.077, 338969.488, -2025.822, 0, 0, -0.3390598, 0.9407648 };
            lc.ExternalSupports.Add(new object[] { 1, tExt, 2, "3", "<nil>", 400.0, -200.0, 0.0, 0.0, 0.0, 0.7071068, 0.7071068 });
            lc.ExtraFields["s"] = "[{\"mode\":1}]";
            var (lok, lerr) = Generator.Validate(lc);
            if (!lok) throw new Exception("Co-located SBB compact should pass Validate (SBB allows overlaps): " + lerr);
            string lcode = Pwb9Codec.EncodeCompact(lc);
            var lback = Pwb9Codec.DecodeToCompact(lcode);
            if (lback.Buildings.Count != 3 || lback.Buildings[2].Length < 11 || Math.Abs(lback.Buildings[2][8] - 1.5) > 1e-6 || Math.Abs(lback.Buildings[2][9] - 0.5) > 1e-6)
                throw new Exception("Scale fields in b record were not preserved on round-trip");
            if (lback.W == null || lback.W.Count != 7 || Math.Abs(lback.W[0] - lc.W[0]) > 1e-6)
                throw new Exception("Anchor world transform w was not preserved on round-trip");
            if (lback.ExternalSupports.Count != 1 || Convert.ToDouble(lback.ExternalSupports[0][6]) != -200.0 || (string)lback.ExternalSupports[0][4] != "<nil>")
                throw new Exception("External support x row was not preserved on round-trip");
            if (!lback.ExtraFields.TryGetValue("s", out var sRaw) || !sRaw.Contains("mode"))
                throw new Exception("Legacy field s was not preserved on round-trip");
            // Test RemoveItem remap of x rows and paint indices
            BlueprintEditor.RemoveItem(lback, 2);
            var (lok2, lerr2) = Generator.Validate(lback);
            if (!lok2) throw new Exception("Validate failed after RemoveItem on overlap compact: " + lerr2);
            if (lback.ExternalSupports.Count != 1 || Convert.ToInt32(lback.ExternalSupports[0][0]) != 1)
                throw new Exception("RemoveItem failed to preserve/remap external support source index");
            // Extractor accepts file text containing co-located SBB code and keeps original code verbatim
            string wrapped = "来自群友的蓝图：\r\n" + lcode + "\r\n游戏内可直接导入。";
            var exList = BlueprintCodeExtractor.ExtractFromText(wrapped);
            if (exList.Count != 1 || exList[0].Code != lcode)
                throw new Exception("Extractor failed on valid co-located SBB code or altered original code");
            _ = tFound; _ = tRoof;
            cases.Add(new Dictionary<string, object> { ["label"] = "import_overlap_w_x_scale", ["name"] = "重叠与外部支撑兼容样例", ["code"] = lcode, ["buildings"] = lc.Buildings.Count, ["w"] = 1, ["d"] = 1, ["floors"] = 1 });
        }

        // 2. Modern setback glass villa (from 青花瓷 / 水镜别墅 patterns)
        {
            var res = Generator.Build(new BuildParams { Name = "现代退台玻璃别墅", Style = "modern", Material = "sf", W = 6, D = 5, Floors = 2, FloorHeightGrids = 3, Stairs = true, FenceTerrace = true, Windows = true, Roof = "flat" });
            var (ok, err) = Generator.Validate(res.Compact); if (!ok) throw new Exception("modern style invalid: " + err);
            if (!res.Compact.Types.Contains("Glass_roof") || !res.Compact.Types.Contains("Glass_wall") || !res.Compact.Types.Contains("Glass_roof"))
                throw new Exception("modern style missing skylight or curtain glass wall");
            int pillars = res.Compact.Buildings.Count(r => Catalog.Data.Items[res.Compact.Types[(int)r[0] - 1]].Role == "pillar");
            int stairs = res.Compact.Buildings.Count(r => Catalog.Data.Items[res.Compact.Types[(int)r[0] - 1]].Role == "stairs");
            if (pillars < 20 || stairs < 6) throw new Exception($"modern style expected colonnade pillars and stairs, got pillars={pillars} stairs={stairs}");
            // Intermediate floor slab must have stair holes (fewer slabs than full rectangle)
            double floorH = 3 * 325;
            int slabsAtF1 = res.Compact.Buildings.Count(r => Math.Abs(r[3] - floorH) < 0.01 && Catalog.Data.Items[res.Compact.Types[(int)r[0] - 1]].Role == "roof");
            // Full podium at floorH has (6+2)*(5+2)=56 cells; slab R0 alone is 30 minus stair holes, total < 56 proves holes exist
            if (slabsAtF1 >= 56) throw new Exception("modern style intermediate slab has no stairwell holes");
            string code = Pwb9Codec.EncodeCompact(res.Compact);
            PreviewRenderer.SavePng(res.Compact, 0, Path.Combine(outDir, "style_modern_sf.png"), 1200, 860);
            cases.Add(new Dictionary<string, object> { ["label"] = "style_modern_sf_6x5", ["name"] = "现代退台玻璃别墅", ["code"] = code, ["buildings"] = res.BuildingCount, ["w"] = 6, ["d"] = 5, ["floors"] = 2 });
        }

        // 3. Colonnade veranda villa (from 两层海边别墅 patterns)
        {
            var res = Generator.Build(new BuildParams { Name = "门洞连廊海边别墅", Style = "colonnade", Material = "ancient", W = 6, D = 5, Floors = 2, FloorHeightGrids = 4, Stairs = true, FenceTerrace = true, Windows = false, Roof = "flat" });
            var (ok, err) = Generator.Validate(res.Compact); if (!ok) throw new Exception("colonnade style invalid: " + err);
            int doorWalls = res.Compact.Buildings.Count(r => res.Compact.Types[(int)r[0] - 1] == "Ancient_DoorWall");
            if (doorWalls != 2 * 4 * (2 * 6 + 2 * 5)) throw new Exception("colonnade style expected exact stacked perimeter DoorWall colonnade (176), got " + doorWalls);
            string code = Pwb9Codec.EncodeCompact(res.Compact);
            PreviewRenderer.SavePng(res.Compact, 0, Path.Combine(outDir, "style_colonnade_ancient.png"), 1200, 860);
            cases.Add(new Dictionary<string, object> { ["label"] = "style_colonnade_ancient_6x5", ["name"] = "门洞连廊海边别墅", ["code"] = code, ["buildings"] = res.BuildingCount, ["w"] = 6, ["d"] = 5, ["floors"] = 2 });
        }

        // 4. Quad terminal platform (from 四联终端 pattern)
        {
            var res = Generator.Build(new BuildParams { Name = "四联终端地基平台", Style = "quad_platform", Material = "ancient", W = 7, D = 3, Floors = 1, Stairs = false, FenceTerrace = false, Windows = false });
            var (ok, err) = Generator.Validate(res.Compact); if (!ok) throw new Exception("quad_platform style invalid: " + err);
            int founds = res.Compact.Buildings.Count(r => Catalog.Data.Items[res.Compact.Types[(int)r[0] - 1]].Role == "foundation");
            if (founds < 600 || !res.Compact.Types.Contains("Glass_DiagonalWall")) throw new Exception($"quad platform expected large octagon deck with diagonal glass trim, founds={founds}");
            var withBox = Generator.Build(new BuildParams { Name = "四联终端平台带终端", Style = "quad_platform", Material = "ancient", W = 7, D = 3, Palbox = true });
            int boxCnt = withBox.Compact.Buildings.Count(r => withBox.Compact.Types[(int)r[0] - 1] == "PalBoxV2");
            if (boxCnt != 4) throw new Exception("quad platform Palbox=true should place exactly 4 PalBoxV2 terminals, got " + boxCnt);
            string code = Pwb9Codec.EncodeCompact(res.Compact);
            PreviewRenderer.SavePng(res.Compact, 0, Path.Combine(outDir, "style_quad_platform.png"), 1200, 860);
            cases.Add(new Dictionary<string, object> { ["label"] = "style_quad_platform", ["name"] = "四联终端地基平台", ["code"] = code, ["buildings"] = res.BuildingCount, ["w"] = 7, ["d"] = 3, ["floors"] = 1 });
        }

        foreach (var (style, name, mat, width, depth) in new[] {
            ("cloister", "月井回廊庭院", "ancient", 9, 9),
            ("citadel", "双塔堡", "stone", 10, 8),
            ("basilica", "晨光十字殿", "sf", 9, 10) })
        {
            var preset = new BuildParams { Style = style, Name = name, Material = mat, W = width,
                D = depth, Floors = 2, FloorHeightGrids = 2, Stairs = true, Windows = true };
            var landmark = Generator.Build(preset).Compact;
            if ((string)BuildParams.ParsePrompt(name)["style"] != style || !Generator.Validate(landmark).Ok)
                throw new Exception(style);
            int CountRole(string role) => landmark.Buildings.Count(row =>
                Catalog.Data.Items[landmark.Types[(int)row[0] - 1]].Role == role);
            if (CountRole("stairs") != 2 || CountRole("roof") != CountRole("foundation") * 2 - 1)
                throw new Exception("楼板或楼梯数量异常 " + style);
            File.WriteAllText(Path.Combine(outDir, style + ".txt"), Pwb9Codec.EncodeCompact(landmark));
            PreviewRenderer.SavePng(landmark, 0, Path.Combine(outDir, style + ".png"), 1000, 720);
        }

        foreach (int width in new[] { 7, 8, 10 })
        {
            var keep = Generator.Build(new BuildParams { Style = "sea_keep", W = width, D = 8,
                Floors = 4, FloorHeightGrids = 2, Roof = "pyramid" }).Compact;
            var decoded = Pwb9Codec.DecodeToCompact(Pwb9Codec.EncodeCompact(keep));
            var deck = decoded.Buildings.Where(b => Catalog.Data.Items[decoded.Types[(int)b[0]-1]].Role == "foundation")
                .Select(b => ((int)b[1], (int)b[2])).ToHashSet();
            var queue = new Queue<(int x, int y)>();
            if (!deck.Remove((0,0))) throw new Exception("海堡中心缺少地基");
            queue.Enqueue((0,0));
            while (queue.TryDequeue(out var cell))
            {
                foreach (var next in new[] { (cell.x + 400,cell.y), (cell.x - 400,cell.y),
                    (cell.x,cell.y + 400), (cell.x,cell.y - 400) })
                    if (deck.Remove(next)) queue.Enqueue(next);
            }
            if (deck.Count != 0) throw new Exception("海堡有孤立地基 " + width);
        }
        foreach (var style in new[] { "lantern", "prow", "butterfly" })
        foreach (int width in Enumerable.Range(7, 4))
        foreach (int depth in Enumerable.Range(7, 4))
        {
            var test = new BuildParams { Style = style, W = width, D = depth, Floors = 2,
                FloorHeightGrids = 2, Stairs = true, Windows = true };
            var shape = Generator.Build(test).Compact;
            var floors = shape.Buildings.Where(row => Catalog.Data.Items[shape.Types[(int)row[0] - 1]].Role == "foundation")
                .Select(row => (row[1], row[2])).ToHashSet();
            var triangles = shape.Buildings.Where(row => Catalog.Data.Items[shape.Types[(int)row[0] - 1]].Role == "triangle_foundation").ToList();
            if (triangles.Count < 4) throw new Exception("缺少三角地基 " + style);
            foreach (var tri in triangles)
            {
                double yaw = Math.Atan2(tri[6],tri[7])*2 + Math.PI/4;
                int dx = Math.Sign(Math.Cos(yaw)), dy = Math.Sign(Math.Sin(yaw));
                if (!floors.Contains((tri[1] + dx*400,tri[2])) || !floors.Contains((tri[1],tri[2] + dy*400)))
                    throw new Exception($"三角地基悬空 {style} {width}×{depth} {tri[1]},{tri[2]}");
                var column = shape.Buildings.Where(b => b[1] == tri[1] && b[2] == tri[2]).ToList();
                var caps = column.Where(b => Catalog.Data.Items[shape.Types[(int)b[0]-1]].Role == "triangle_roof").ToList();
                if (caps.Count != 2 || caps.Any(b => b[6] != tri[6] || b[7] != tri[7]))
                    throw new Exception($"三角楼板方向错误 {style}");
                if (!column.Any(b => Catalog.Data.Items[shape.Types[(int)b[0]-1]].Role == "diagonal_wall"))
                    throw new Exception("缺少对角墙");
            }
        }
        foreach (var mat in new[] { "wood", "stone", "metal", "glass", "ancient", "sf", "japanese" })
        {
            var octagon = Generator.Build(new BuildParams { Style = "lantern", Material = mat, W = 9, D = 9, Floors = 2 }).Compact;
            Pwb9Codec.DecodeToCompact(Pwb9Codec.EncodeCompact(octagon));
            if (octagon.Types.Any(type => !Catalog.Data.Items.ContainsKey(type))) throw new Exception("无效材质 " + mat);
        }
        var workshop = Generator.Build(new BuildParams { W=10, D=10, Floors=1, FloorHeightGrids=3 }).Compact;
        var originalCode = Pwb9Codec.EncodeCompact(workshop);
        var production = new[] { true, true, true };
        var zoning = new BaseLayout(workshop, 35, true, production, 8, 1);
        foreach (var item in zoning.Layout.Where(item=>BaseLayout.Lines.Contains(item.Site.Id)))
        {
            // The test room spans -200 through 3800 cm along each axis.
            if (item.Width!=3 || item.Depth!=3 || item.Site.X<800 || item.Site.X>2800 ||
                item.Site.Y<800 || item.Site.Y>2800)
                throw new Exception("流水线与外墙净距不足一格");
        }
        var zonedCode = Pwb9Codec.EncodeCompact(zoning.Result);
        var reopened = Pwb9Codec.DecodeToCompact(zonedCode);
        if (zoning.Added != 13 || zoning.Virtual || originalCode != Pwb9Codec.EncodeCompact(workshop)
            || !Generator.Validate(reopened).Ok || reopened.Anchor != workshop.Anchor
            || reopened.Connections.Count != workshop.Connections.Count + 26
            || new BaseLayout(reopened, 35, true, production, 8, 1).Added != 0)
            throw new Exception("基地规划数量、连接或重复应用异常 " + string.Join(" ",zoning.Summary));
        var limited = new BaseLayout(workshop, 5, false, production, 8, 1);
        if (!limited.Virtual || limited.Layout.Any(item => item.Label.Length > 0 &&
            !limited.Covered(item.Site.X, item.Site.Y))) throw new Exception("终端覆盖范围异常");
        File.WriteAllText(Path.Combine(outDir, "workshop.txt"), zonedCode);
        PreviewRenderer.SavePng(reopened, 0, Path.Combine(outDir, "workshop.png"), 1200, 900, true);
        var towerOptions = new BuildParams {Style="pagoda",W=9,D=9,Floors=3,FloorHeightGrids=2,
            Material="japanese",Roof="pyramid",Anchor="back_right",DoorSide="right",Palbox=true,FenceTerrace=true};
        var towerCheck = Generator.Build(towerOptions).Compact;
        var towerRoles = towerCheck.Buildings.GroupBy(row=>Catalog.Data.Items[towerCheck.Types[(int)row[0]-1]].Role)
            .ToDictionary(group=>group.Key,group=>group.ToList());
        if(towerRoles["palbox"].Count!=1 || towerRoles["fence"].Count==0 ||
            !towerRoles["door_wall"].Any(r=>r[3]==0 && r[1]>0) ||
            towerRoles["foundation"].Any(r=>r[2]>0 || r[1]>0))
            throw new Exception("天守阁朝向、终端、围栏或外沿锚点异常");
        File.WriteAllText(Path.Combine(outDir,"tower_options.txt"), Pwb9Codec.EncodeCompact(towerCheck));
        var templateWindow = new MainWindow();
        var slot = GetField<ComboBox>(templateWindow,"_cbPaintSlot");
        slot.SelectedIndex = 2;
        templateWindow.ApplySlot(0xC45289);
        var hexBox = GetField<TextBox>(templateWindow,"_txtPaintHex");
        var paintedSlot = Pwb9Codec.DecodeToCompact(GetField<string>(templateWindow,"_currentCode"));
        if (!hexBox.Text.Equals("C45289",StringComparison.OrdinalIgnoreCase) ||
            !paintedSlot.Paints.Any(pair=>pair[1]==0xC45289))
            throw new Exception("地基色槽未同步 HEX 或蓝图码");
        templateWindow.ApplySlot(null);
        if (hexBox.Text.Length != 0) throw new Exception("色槽未清空");
        templateWindow.RestorePaint(false);
        var buttons = GetField<Dictionary<string, Button>>(templateWindow, "_templateButtons");
        if (buttons.Count != 21) throw new Exception("模板数量异常");
        foreach (var (key, button) in buttons)
        {
            var before = GetField<CompactData>(templateWindow, "_currentCompact");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var after = GetField<CompactData>(templateWindow, "_currentCompact");
            if (before == after || GetField<BuildParams>(templateWindow, "_params").Style != key ||
                !Generator.Validate(after).Ok) throw new Exception("模板切换失败 " + key);
            var anchor = after.Buildings[after.Anchor - 1];
            if (anchor[1] != 0 || anchor[2] != 0 || anchor[3] != 0 ||
                after.Buildings.Any(row => row[2] < 0 &&
                    Catalog.Data.Items[after.Types[(int)row[0] - 1]].Role is "foundation" or "triangle_foundation"))
                throw new Exception("模板锚点不在前沿 " + key);
            Directory.CreateDirectory(Path.Combine(outDir,"Thumbnails"));
            PreviewRenderer.SavePng(after,0,Path.Combine(outDir,"Thumbnails",key+".png"),440,304,thumbnail:true);
            if (PlanTemplates.Presets.ContainsKey(key) || key is "sea_keep" or "lantern" or "prow" or "butterfly" or "station" or "pagoda" or "arena")
            {
                if ((string)BuildParams.ParsePrompt(button.Content.ToString()!)["style"] != key)
                    throw new Exception("模板提示词错误 " + key);
                File.WriteAllText(Path.Combine(outDir, key + ".txt"), Pwb9Codec.EncodeCompact(after));
                PreviewRenderer.SavePng(after, 0, Path.Combine(outDir, key + ".png"), 1200, 900);
            }
        }

        buttons["sea_keep"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var list = GetField<ListBox>(templateWindow, "_lstParts");
        var group = GetField<ComboBox>(templateWindow, "_partGroup");
        var original = GetField<string>(templateWindow, "_currentCode");
        group.SelectedItem = "墙体";
        list.SelectAll();
        var ids = templateWindow.SelectedParts();
        if (ids.Count < 20 || ids.Contains(1)) throw new Exception("筛选未保留构件编号");
        GetField<TextBox>(templateWindow, "_batchHex").Text = "#1772A9";
        var layout = (FrameworkElement)templateWindow.Content;
        layout.Measure(new Size(1560, 900));
        layout.Arrange(new Rect(0, 0, 1560, 900));
        layout.UpdateLayout();
        var screenshot = new RenderTargetBitmap(1560, 900, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        screenshot.Render(layout);
        SaveBitmapSourcePng(screenshot, Path.Combine(outDir, "batch_selection.png"));
        var preview = GetField<Image>(templateWindow, "_previewImage");
        var parent = (Grid)preview.Parent;
        double half = parent.ActualWidth / 2;
        templateWindow.SelectPreviewArea(new Rect(0, 0, half, parent.ActualHeight), false);
        if (list.SelectedItems.Count == 0 || list.SelectedItems.Count >= ids.Count)
            throw new Exception("半幅框选失败");
        templateWindow.SelectPreviewArea(new Rect(half, 0, half, parent.ActualHeight), true);
        if (!ids.SetEquals(templateWindow.SelectedParts())) throw new Exception("追加框选范围不匹配");
        templateWindow.ChangePaint(false);
        var colored = GetField<string>(templateWindow, "_currentCode");
        var roundtrip = Pwb9Codec.DecodeToCompact(colored);
        if (!ids.SetEquals(roundtrip.Paints.Where(p => p[1] == 0x1772A9).Select(p => p[0])))
            throw new Exception("筛选后批量涂色范围错误");
        templateWindow.RestorePaint(false);
        if (GetField<string>(templateWindow, "_currentCode") != original) throw new Exception("撤销未还原蓝图");
        templateWindow.RestorePaint(true);
        if (GetField<string>(templateWindow, "_currentCode") != colored) throw new Exception("重做未还原蓝图");
        templateWindow.ChangePaint(true);
        if (GetField<CompactData>(templateWindow, "_currentCompact").Paints.Any(p => ids.Contains(p[0])))
            throw new Exception("批量清色失败");
        buttons["classic"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (GetField<Button>(templateWindow, "_undoButton").IsEnabled || list.SelectedItems.Count != 1)
            throw new Exception("切换蓝图后仍有旧历史或旧选区");
        var mixed = GetField<CompactData>(templateWindow, "_currentCompact");
        BlueprintEditor.AddItem(mixed, "PalBoxV2", 5000, 5000, 0, 0);
        templateWindow.RefreshPartsList();
        list.SelectAll();
        templateWindow.ChangePaint(false);
        if (mixed.Paints.Count == 0 || mixed.Paints.Any(p => p[0] == mixed.Buildings.Count))
            throw new Exception("混选未跳过终端");
        templateWindow.Close();

        var edited = ReferenceImageAnalyzer.Analyze(synPlan, "plan", 10);
        Array.Clear(edited.PlanBuilt!);
        Array.Clear(edited.PlanAccent!);
        Array.Clear(edited.PlanWater!);
        edited.TrimPlan = true;
        edited.PlanBuilt![1, 2] = edited.PlanBuilt[2, 2] = edited.PlanBuilt[1, 3] = true;
        var rebuilt = ReferenceImageAnalyzer.GenerateApproximate(synPlan, "校正", editedPlan: edited).Result.Compact;
        if (rebuilt.Buildings.Count(row => Catalog.Data.Items[rebuilt.Types[(int)row[0] - 1]].Role == "foundation") != 3)
            throw new Exception("校正网格被覆盖");
        Pwb9Codec.EncodeCompact(rebuilt);

        // Prompt style keyword parsing
        var mpModern = BuildParams.ParsePrompt("5x4 现代退台玻璃幕墙别墅 挑檐");
        if (!mpModern.TryGetValue("style", out var smO) || (string)smO != "modern") throw new Exception("Prompt keyword 现代退台 should map to modern style");
        var mpCol = BuildParams.ParsePrompt("门洞连廊 海边别墅");
        if (!mpCol.TryGetValue("style", out var scO) || (string)scO != "colonnade") throw new Exception("Prompt keyword 门洞连廊 should map to colonnade style");


        // Render sample preview PNG for visual inspection
        var glassPreview = Generator.Build(new BuildParams { Name = "火柴盒", W = 4, D = 4, Floors = 2, Material = "glass", FenceTerrace = true, Palbox = true });
        string pngPath = Path.Combine(outDir, "preview_sample.png");
        PreviewRenderer.SavePng(glassPreview.Compact, 0, pngPath, 1200, 860);

        // Render the exact 4x3 4-floor stone+fence building from the user's bug report
        var reportPreview = Generator.Build(new BuildParams { Name = "修复后4x3四层石宅", W = 4, D = 3, Floors = 4, Material = "stone", Roof = "flat", Windows = true, FenceTerrace = true, Palbox = false });
        PreviewRenderer.SavePng(reportPreview.Compact, 0, Path.Combine(outDir, "preview_report_4x3_4f.png"), 1200, 860);

        string codesJson = JsonSerializer.Serialize(cases, new JsonSerializerOptions { WriteIndented = false });
        File.WriteAllText(Path.Combine(outDir, "selftest_codes.json"), codesJson);
        Console.WriteLine($"SELFTEST_OK cases={cases.Count} out={outDir}");
        return 0;
    }

    public static void VerifyClosedPerimeter(CompactData c, BuildParams p)
    {
        (int ai, int aj) = p.Anchor switch
        {
            "front_right" => (p.W - 1, 0),
            "back_left" => (0, p.D - 1),
            "back_right" => (p.W - 1, p.D - 1),
            _ => (0, 0),
        };
        int subW = p.FloorHeightGrids;
        var expected = new HashSet<string>();
        for (int f = 0; f < p.Floors; f++)
        for (int k = 0; k < subW; k++)
        {
            int z = (f * subW + k) * 325;
            for (int i = 0; i < p.W; i++)
            {
                int lx = (i - ai) * 400;
                expected.Add($"{lx},{(0 - aj) * 400 - 200},{z}");
                expected.Add($"{lx},{(p.D - 1 - aj) * 400 + 200},{z}");
            }
            for (int j = 0; j < p.D; j++)
            {
                int ly = (j - aj) * 400;
                expected.Add($"{(0 - ai) * 400 - 200},{ly},{z}");
                expected.Add($"{(p.W - 1 - ai) * 400 + 200},{ly},{z}");
            }
        }
        if (expected.Count != 2 * (p.W + p.D) * p.Floors * subW)
            throw new Exception($"Expected set math error for w={p.W} d={p.D} subW={subW}");

        var actual = new List<string>();
        foreach (var r in c.Buildings)
        {
            string bid = c.Types[(int)r[0] - 1];
            if (!Catalog.Data.Items.TryGetValue(bid, out var item)) continue;
            if (item.Role != "wall" && item.Role != "window_wall" && item.Role != "door_wall") continue;
            actual.Add($"{(int)Math.Round(r[1])},{(int)Math.Round(r[2])},{(int)Math.Round(r[3])}");
        }
        if (actual.Count != expected.Count)
            throw new Exception($"Perimeter wall count mismatch for w={p.W} d={p.D} f={p.Floors}: got {actual.Count}, expected {expected.Count}");
        var actualSet = new HashSet<string>(actual);
        if (actualSet.Count != actual.Count)
            throw new Exception($"Duplicate perimeter wall positions for w={p.W} d={p.D} f={p.Floors}");
        foreach (var k in expected)
            if (!actualSet.Contains(k)) throw new Exception($"Missing perimeter wall at {k} for w={p.W} d={p.D} f={p.Floors}");
    }

    public static void VerifyStairLayout(CompactData c, BuildParams p)
    {
        var stairRows = c.Buildings.Where(r => Catalog.Data.Items[c.Types[(int)r[0] - 1]].Role == "stairs").ToList();
        var roofRows = c.Buildings.Where(r => Catalog.Data.Items[c.Types[(int)r[0] - 1]].Role is "roof" or "pyramid_roof").ToList();
        if (!p.Stairs || p.Floors <= 1)
        {
            if (stairRows.Count != 0) throw new Exception($"Expected no stairs when stairs disabled or single floor, got {stairRows.Count}");
            return;
        }
        int subW = p.FloorHeightGrids;
        double floorH = subW * 325;
        int lanesExpected = Math.Min(p.W, p.D) >= 2 ? 2 : 1;
        int expectedTotal = (p.Floors - 1) * subW * lanesExpected;
        if (stairRows.Count != expectedTotal)
            throw new Exception($"Stair count mismatch for {p.W}x{p.D} floors={p.Floors} fhg={subW}: got {stairRows.Count}, expected {expectedTotal}");

        for (int f = 0; f < p.Floors - 1; f++)
        {
            double baseZ = f * floorH;
            double topSlabZ = (f + 1) * floorH;
            // Bottom step positions of this flight: stair0 of each lane sits on solid floor (slab exists below it)
            var bottomSteps = stairRows.Where(r => Math.Abs(r[3] - baseZ) < 0.01).ToList();
            if (bottomSteps.Count != lanesExpected) throw new Exception($"Flight {f} bottom steps count {bottomSteps.Count} != {lanesExpected}");
            foreach (var b in bottomSteps)
            {
                if (b[4] != 0 || b[5] != 0) throw new Exception("Stair quaternion has unexpected pitch/roll");
                // For flight 0 floor is foundation (z=0); for f>=1 there must be a solid floor slab at (x, y, baseZ)
                if (f >= 1)
                {
                    bool slabUnder = roofRows.Any(rr => Math.Abs(rr[1] - b[1]) < 0.5 && Math.Abs(rr[2] - b[2]) < 0.5 && Math.Abs(rr[3] - baseZ) < 0.5);
                    if (!slabUnder) throw new Exception($"Flight {f} bottom stair at ({b[1]},{b[2]}) has no floor slab beneath it");
                }
            }
            // Top step of each lane must pass through a hole (NO slab at its (x,y) at slab z)
            var topSteps = stairRows.Where(r => Math.Abs(r[3] - (baseZ + (subW - 1) * 325)) < 0.01).ToList();
            if (topSteps.Count != lanesExpected) throw new Exception($"Flight {f} top steps count {topSteps.Count} != {lanesExpected}");
            foreach (var t in topSteps)
            {
                bool slabAboveHole = roofRows.Any(rr => Math.Abs(rr[1] - t[1]) < 0.5 && Math.Abs(rr[2] - t[2]) < 0.5 && Math.Abs(rr[3] - topSlabZ) < 0.5);
                if (slabAboveHole) throw new Exception($"Stairwell hole missing above top stair at ({t[1]},{t[2]},{topSlabZ})");
            }
            // All intermediate stair heights present with lanesExpected steps each
            for (int k = 0; k < subW; k++)
            {
                double zk = baseZ + k * 325;
                int cnt = stairRows.Count(r => Math.Abs(r[3] - zk) < 0.01);
                if (cnt != lanesExpected) throw new Exception($"Step course k={k} at z={zk} has {cnt} stairs, expected {lanesExpected}");
            }
            // Interior slab keeps exactly W*D - holes roof pieces
            int slabPieces = roofRows.Count(rr => Math.Abs(rr[3] - topSlabZ) < 0.5);
            if (f < p.Floors - 1 || true)
            {
                // Only check intermediate slabs here; top roof checked below
                if (topSlabZ < p.Floors * floorH - 0.5 && slabPieces != p.W * p.D - lanesExpected)
                    throw new Exception($"Intermediate slab at z={topSlabZ} has {slabPieces} panels, expected {p.W * p.D - lanesExpected}");
            }
        }
        int topRoofPanels = roofRows.Count(rr => Math.Abs(rr[3] - p.Floors * floorH) < 0.5);
        if (topRoofPanels != p.W * p.D) throw new Exception($"Top roof must remain closed: got {topRoofPanels}, expected {p.W * p.D}");
    }

    public static int RunReferenceBatch(string inputDir, string outputDir, string? overridesPath = null)
    {
        JsonDocument? ovDoc = !string.IsNullOrEmpty(overridesPath) && File.Exists(overridesPath)
            ? JsonDocument.Parse(File.ReadAllText(overridesPath))
            : null;
        Directory.CreateDirectory(outputDir);
        string codeDir = Path.Combine(outputDir, "生成蓝图码");
        string cmpDir = Path.Combine(outputDir, "对比图");
        Directory.CreateDirectory(codeDir);
        Directory.CreateDirectory(cmpDir);
        var files = Directory.GetFiles(inputDir, "*.png").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        var items = new List<Dictionary<string, object>>();
        foreach (string file in files)
        {
            string baseName = Path.GetFileNameWithoutExtension(file);
            try
            {
                // Same pipeline as MainWindow via shared ReferenceImageAnalyzer.GenerateApproximate
                var bmp = ReferenceImageAnalyzer.LoadBitmapSource(file, 512);
                string name = string.Join("_", (baseName + "_近似").Split(Path.GetInvalidFileNameChars()));
                int ovFloors = 0, ovW = 0, ovD = 0;
                string roofSel = "auto", matSel = "", viewSel = "auto";
                int? manualRoofHex = null;
                bool hasOverride = false;
                if (ovDoc != null && ovDoc.RootElement.TryGetProperty(baseName, out var ov))
                {
                    hasOverride = true;
                    if (ov.TryGetProperty("floors", out var fEl)) ovFloors = fEl.GetInt32();
                    if (ov.TryGetProperty("w", out var wEl)) ovW = wEl.GetInt32();
                    if (ov.TryGetProperty("d", out var dEl)) ovD = dEl.GetInt32();
                    if (ov.TryGetProperty("roof", out var rEl)) roofSel = rEl.GetString() ?? "auto";
                    if (ov.TryGetProperty("material", out var mEl)) matSel = mEl.GetString() ?? "";
                    if (ov.TryGetProperty("view_mode", out var vmEl)) viewSel = vmEl.GetString() ?? "auto";
                    if (ov.TryGetProperty("roof_hex", out var rhEl)) manualRoofHex = PaintHelper.ParseHexColor(rhEl.GetString()!);
                }
                var firstPass = ReferenceImageAnalyzer.GenerateApproximate(bmp, name, viewSel, ovFloors, ovW, roofSel, true);
                var a = firstPass.Analysis;
                var bp = firstPass.Params;
                var res = firstPass.Result;
                string autoRoofHex = PaintHelper.ToHex(a.RoofColor24);
                string autoMat = a.SuggestedMaterial;
    
                if (manualRoofHex.HasValue || !string.IsNullOrEmpty(matSel) || ovD > 0)
                {
                    if (manualRoofHex.HasValue) a.RoofColor24 = manualRoofHex.Value;
                    var hints = new Dictionary<string,object>();
                    if (!string.IsNullOrEmpty(matSel)) hints["material"] = matSel;
                    if (a.ViewMode != "plan" && ovD > 0) hints["d"] = ovD;
                    (a,res,bp) = ReferenceImageAnalyzer.GenerateApproximate(bmp,name,viewSel,ovFloors,ovW,roofSel,true,a,overrides:hints);
                }
                string code = Pwb9Codec.EncodeCompact(res.Compact);
                string codePath = Path.Combine(codeDir, baseName + "_近似蓝图码.txt");
                File.WriteAllText(codePath, code);
                string cmpPath = Path.Combine(cmpDir, baseName + "_对比.png");
                SaveReferenceComparisonPng(bmp, res.Compact, cmpPath, a);
                items.Add(new Dictionary<string, object>
                {
                    ["name"] = baseName,
                    ["source"] = file,
                    ["wall_hex"] = PaintHelper.ToHex(a.WallColor24),
                    ["roof_hex"] = PaintHelper.ToHex(a.RoofColor24),
                    ["foundation_hex"] = PaintHelper.ToHex(a.FoundationColor24),
                    ["wall_color24"] = a.WallColor24,
                    ["roof_color24"] = a.RoofColor24,
                    ["material"] = bp.Material,
                    ["auto_material"] = autoMat,
                    ["auto_roof_hex"] = autoRoofHex,
                    ["roof"] = bp.Roof,
                    ["peak_rise"] = Math.Round(a.PeakRiseRatio, 3),
                    ["body_aspect"] = Math.Round(a.BodyAspect, 3),
                    ["w"] = bp.W,
                    ["d"] = bp.D,
                    ["floors"] = bp.Floors,
                    ["has_override"] = hasOverride,
                    ["auto_roof"] = a.SuggestedRoof,
                    ["auto_w"] = a.SuggestedW,
                    ["auto_d"] = a.SuggestedD,
                    ["auto_floors"] = a.SuggestedFloors,
                    ["view_mode"] = a.ViewMode,
                    ["buildings"] = res.BuildingCount,
                    ["painted"] = res.Compact.Paints.Count,
                    ["code"] = code,
                    ["code_file"] = codePath,
                    ["compare_png"] = cmpPath,
                    ["summary"] = a.SummaryText(),
                });
                string sizeStr = a.ViewMode == "plan" ? $"{a.PlanWidth}x{a.PlanDepth}plan/{bp.Floors}fl" : $"{bp.W}x{bp.D}x{bp.Floors}";
                Console.WriteLine($"REF_OK {baseName} ({a.ViewMode}): wall={PaintHelper.ToHex(a.WallColor24)} roof={PaintHelper.ToHex(a.RoofColor24)} roofType={bp.Roof} size={sizeStr} n={res.BuildingCount} painted={res.Compact.Paints.Count}");
            }
            catch (Exception ex)
            {
                items.Add(new Dictionary<string,object> { ["source"]=file, ["error"]=ex.Message });
                Console.Error.WriteLine($"REF_FAILED {baseName} {ex.Message}");
            }
        }
        File.WriteAllText(Path.Combine(outputDir, "refbatch_result.json"), JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        if (items.Any(item=>item.ContainsKey("error"))) return 1;
        return 0;
    }

    private static void SaveReferenceComparisonPng(BitmapSource reference, CompactData generated, string path, ReferenceAnalysisResult? refAnalysis = null)
    {
        if (refAnalysis?.ViewMode == "plan" && refAnalysis.PlanBuilt != null)
        {
            int pw = 1560, ph = 600, pcw = pw / 3;
            var visP = new System.Windows.Media.DrawingVisual();
            using (var dc = visP.RenderOpen())
            {
                dc.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x1B, 0x26)), null, new System.Windows.Rect(0, 0, pw, ph));
                var font = new System.Windows.Media.Typeface("Microsoft YaHei UI");
                System.Windows.FlowDirection fl = System.Windows.FlowDirection.LeftToRight;
                var cCulture = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
                dc.DrawText(new System.Windows.Media.FormattedText("参考图", cCulture, fl, font, 24, System.Windows.Media.Brushes.White, 1.0), new System.Windows.Point(32, 24));
                dc.DrawText(new System.Windows.Media.FormattedText("重建俯视平面布局", cCulture, fl, font, 24, System.Windows.Media.Brushes.White, 1.0), new System.Windows.Point(pcw + 32, 24));
                dc.DrawText(new System.Windows.Media.FormattedText("生成的 SBB 3D 蓝图（已涂色）", cCulture, fl, font, 24, System.Windows.Media.Brushes.White, 1.0), new System.Windows.Point(pcw * 2 + 32, 24));

                double s = Math.Min((pcw - 90) / (double)reference.PixelWidth, (ph - 140) / (double)reference.PixelHeight);
                double rw = reference.PixelWidth * s, rh = reference.PixelHeight * s;
                dc.DrawImage(reference, new System.Windows.Rect((pcw - rw) / 2, 80 + (ph - 130 - rh) / 2, rw, rh));
                dc.DrawImage(PlanReconstructor.RenderPlanMap(refAnalysis, pcw - 24, ph - 100), new System.Windows.Rect(pcw + 12, 68, pcw - 24, ph - 100));
                var gd = PreviewRenderer.RenderDrawing(generated, 0, pcw - 24, ph - 120, 0, false);
                dc.DrawImage(gd, new System.Windows.Rect(pcw * 2 + 12, 74, pcw - 24, ph - 120));
            }
            var diP = new System.Windows.Media.DrawingImage(visP.Drawing);
            diP.Freeze();
            var rtbP = new System.Windows.Media.Imaging.RenderTargetBitmap(pw, ph, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var dvP = new System.Windows.Media.DrawingVisual();
            using (var dctx = dvP.RenderOpen()) dctx.DrawImage(diP, new System.Windows.Rect(0, 0, pw, ph));
            rtbP.Render(dvP);
            using (var fsP = System.IO.File.Create(path))
            {
                var encP = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encP.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtbP));
                encP.Save(fsP);
            }
            return;
        }

        int w = 1400, h = 640;
        var vis = new System.Windows.Media.DrawingVisual();
        using (var dc = vis.RenderOpen())
        {
            dc.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x1B, 0x26)), null, new System.Windows.Rect(0, 0, w, h));
            var font = new System.Windows.Media.Typeface("Microsoft YaHei UI");
            dc.DrawText(new System.Windows.Media.FormattedText("参考图（程序分析配色与轮廓）", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), System.Windows.FlowDirection.LeftToRight, font, 26, System.Windows.Media.Brushes.White, 1.0), new System.Windows.Point(40, 24));
            dc.DrawText(new System.Windows.Media.FormattedText("生成的近似 SBB 蓝图（已写入官方涂色字段 p）", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"), System.Windows.FlowDirection.LeftToRight, font, 26, System.Windows.Media.Brushes.White, 1.0), new System.Windows.Point(w / 2 + 20, 24));

            double s = Math.Min((w / 2 - 120) / (double)reference.PixelWidth, (h - 120) / (double)reference.PixelHeight);
            double rw = reference.PixelWidth * s, rh = reference.PixelHeight * s;
            dc.DrawImage(reference, new System.Windows.Rect((w / 2 - rw) / 2, 80 + (h - 120 - rh) / 2, rw, rh));

            var gd = PreviewRenderer.RenderDrawing(generated, 0, w / 2 - 40, h - 100, 0, false);
            dc.DrawImage(gd, new System.Windows.Rect(w / 2 + 20, 70, w / 2 - 40, h - 100));
        }
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(vis);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private static int RunGridTest(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var list = new List<Dictionary<string, object>>();
        int n = 0;
        foreach (int w in new[] { 1, 2, 4, 5 })
            foreach (int d in new[] { 1, 3, 6 })
                foreach (string anchor in new[] { "front_left", "front_right", "back_left", "back_right" })
                {
                    bool fence = (n % 2 == 0);
                    var p = new BuildParams { Name = $"网格{n}", W = w, D = d, Floors = 3, FloorHeightGrids = 1, Stairs = false, Material = "stone", Roof = "flat", Windows = true, FenceTerrace = fence, Anchor = anchor };
                    var res = Generator.Build(p);
                    VerifyClosedPerimeter(res.Compact, p);
                    string code = Pwb9Codec.EncodeCompact(res.Compact);
                    list.Add(new Dictionary<string, object> { ["label"] = $"w{w}_d{d}_{anchor}_f{Convert.ToInt32(fence)}", ["code"] = code, ["w"] = w, ["d"] = d, ["floors"] = 3, ["fence"] = fence });
                    n++;
                }
        File.WriteAllText(Path.Combine(outDir, "gridtest_codes.json"), JsonSerializer.Serialize(list));
        Console.WriteLine($"GRIDTEST_OK cases={n}");
        return 0;
    }
}














