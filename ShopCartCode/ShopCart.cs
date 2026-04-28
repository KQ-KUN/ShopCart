using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace ShopCart;

[ModInitializer("ModLoaded")]
public static class ShopCart
{
    public const string ModId = "ShopCart";

    private static readonly Dictionary<string, MerchantItemInfo> _items = new();
    private static readonly HashSet<string> _selected = new();
    private static readonly HashSet<string> _connected = new();

    private static PanelContainer? _panel;
    private static RichTextLabel? _title;
    private static Label? _line1;
    private static Label? _line2;
    private static Label? _line3;
    private static Label? _line4;
    private static RichTextLabel? _itemsLabel;

    private static bool _dragging = false;
    private static Vector2 _dragOffset = Vector2.Zero;

    private const float PanelMinWidth = 220f;
    private const float PanelMaxWidth = 320f;
    private const float PanelHeight = 285f;

    public static void ModLoaded()
    {
        GD.Print("SHOPCART_STABLE_RELEASE_V2");

        Harmony harmony = new(ModId);
        harmony.PatchAll();

        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;

        var existing = tree.Root.GetNodeOrNull<Node>("ShopCartLayer");
        if (existing != null)
            return;

        var layer = new CanvasLayer();
        layer.Name = "ShopCartLayer";
        layer.Layer = 100;

        _panel = BuildPanel();
        layer.AddChild(_panel);

        tree.Root.CallDeferred(Node.MethodName.AddChild, layer);

        StartCartLoop();
    }

    private static PanelContainer BuildPanel()
    {
        var panel = new PanelContainer();
        panel.Name = "ShopCartPanel";

        panel.AnchorLeft = 0;
        panel.AnchorRight = 0;
        panel.AnchorTop = 0;
        panel.AnchorBottom = 0;

        panel.OffsetLeft = 24;
        panel.OffsetRight = 24 + PanelMinWidth;
        panel.OffsetTop = 110;
        panel.OffsetBottom = 110 + PanelHeight;

        panel.Visible = false;
        panel.MouseFilter = Control.MouseFilterEnum.Stop;

        var panelStyle = new StyleBoxFlat();
        panelStyle.BgColor = new Color("1b1511");
        panelStyle.BorderColor = new Color("b88a3b");
        panelStyle.SetBorderWidthAll(2);
        panelStyle.SetCornerRadiusAll(12);
        panelStyle.ShadowColor = new Color(0, 0, 0, 0.42f);
        panelStyle.ShadowSize = 8;
        panel.AddThemeStyleboxOverride("panel", panelStyle);

        panel.GuiInput += OnPanelGuiInput;

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", 0);

        rootVBox.AddChild(BuildHeader());
        rootVBox.AddChild(BuildBody());

        panel.AddChild(rootVBox);

        return panel;
    }

    private static Control BuildHeader()
    {
        var header = new PanelContainer();
        header.CustomMinimumSize = new Vector2(0, 46);
        header.MouseFilter = Control.MouseFilterEnum.Ignore;

        var headerStyle = new StyleBoxFlat();
        headerStyle.BgColor = new Color("2a1f17");
        headerStyle.BorderColor = new Color("d1a14a");
        headerStyle.SetBorderWidthAll(0);
        headerStyle.BorderWidthBottom = 1;
        headerStyle.CornerRadiusTopLeft = 10;
        headerStyle.CornerRadiusTopRight = 10;
        header.AddThemeStyleboxOverride("panel", headerStyle);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 6);

        _title = new RichTextLabel();
        _title.BbcodeEnabled = true;
        _title.ScrollActive = false;
        _title.FitContent = true;
        _title.MouseFilter = Control.MouseFilterEnum.Ignore;
        _title.Text = "[b]商店购物车[/b]";
        _title.AddThemeFontSizeOverride("normal_font_size", 20);
        _title.AddThemeColorOverride("default_color", new Color("f3d39a"));
        _title.AddThemeColorOverride("font_outline_color", new Color("3a2716"));
        _title.AddThemeConstantOverride("outline_size", 2);

        margin.AddChild(_title);
        header.AddChild(margin);

        return header;
    }

    private static Control BuildBody()
    {
        var bodyMargin = new MarginContainer();
        bodyMargin.AddThemeConstantOverride("margin_left", 12);
        bodyMargin.AddThemeConstantOverride("margin_right", 12);
        bodyMargin.AddThemeConstantOverride("margin_top", 10);
        bodyMargin.AddThemeConstantOverride("margin_bottom", 12);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);

        _line1 = MakeInfoLabel("当前金币：0");
        _line2 = MakeInfoLabel("预购数量：0");
        _line3 = MakeInfoLabel("预购总价：0");
        _line4 = MakeInfoLabel("购买后剩余：0");

        var clearButton = MakeActionButton("清空预购");
        clearButton.Pressed += ClearSelectionsOnly;

        var sectionLabel = new RichTextLabel();
        sectionLabel.BbcodeEnabled = true;
        sectionLabel.ScrollActive = false;
        sectionLabel.FitContent = true;
        sectionLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        sectionLabel.Text = "[b]预购清单[/b]";
        sectionLabel.AddThemeFontSizeOverride("normal_font_size", 17);
        sectionLabel.AddThemeColorOverride("default_color", new Color("f0c982"));

        _itemsLabel = new RichTextLabel();
        _itemsLabel.BbcodeEnabled = false;
        _itemsLabel.ScrollActive = true;
        _itemsLabel.FitContent = false;
        _itemsLabel.CustomMinimumSize = new Vector2(0, 78);
        _itemsLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _itemsLabel.Text = "还没有预购商品";
        _itemsLabel.AddThemeFontSizeOverride("normal_font_size", 15);
        _itemsLabel.AddThemeColorOverride("default_color", new Color("f5e7cc"));
        _itemsLabel.AddThemeColorOverride("font_outline_color", new Color("23170f"));
        _itemsLabel.AddThemeConstantOverride("outline_size", 1);

        var itemsStyle = new StyleBoxFlat();
        itemsStyle.BgColor = new Color("221913");
        itemsStyle.BorderColor = new Color("8f6b35");
        itemsStyle.SetBorderWidthAll(1);
        itemsStyle.SetCornerRadiusAll(8);
        itemsStyle.ContentMarginLeft = 8;
        itemsStyle.ContentMarginRight = 8;
        itemsStyle.ContentMarginTop = 8;
        itemsStyle.ContentMarginBottom = 8;
        _itemsLabel.AddThemeStyleboxOverride("normal", itemsStyle);

        var dragTip = new Label();
        dragTip.Text = "可直接拖动面板";
        dragTip.AddThemeFontSizeOverride("font_size", 13);
        dragTip.AddThemeColorOverride("font_color", new Color("c8aa74"));

        vbox.AddChild(_line1);
        vbox.AddChild(_line2);
        vbox.AddChild(_line3);
        vbox.AddChild(_line4);
        vbox.AddChild(clearButton);
        vbox.AddChild(sectionLabel);
        vbox.AddChild(_itemsLabel);
        vbox.AddChild(dragTip);

        bodyMargin.AddChild(vbox);
        return bodyMargin;
    }

    private static Button MakeActionButton(string text)
    {
        var button = new Button();
        button.Text = text;
        button.CustomMinimumSize = new Vector2(0, 34);
        button.AddThemeFontSizeOverride("font_size", 16);
        button.AddThemeColorOverride("font_color", new Color("f7dfb3"));
        button.AddThemeColorOverride("font_pressed_color", new Color("fff1d6"));
        button.AddThemeColorOverride("font_hover_color", new Color("fff1d6"));
        button.AddThemeColorOverride("font_focus_color", new Color("fff1d6"));

        var buttonNormal = new StyleBoxFlat();
        buttonNormal.BgColor = new Color("3a2a1c");
        buttonNormal.BorderColor = new Color("b88a3b");
        buttonNormal.SetBorderWidthAll(1);
        buttonNormal.SetCornerRadiusAll(8);

        var buttonHover = new StyleBoxFlat();
        buttonHover.BgColor = new Color("4b3622");
        buttonHover.BorderColor = new Color("d1a14a");
        buttonHover.SetBorderWidthAll(1);
        buttonHover.SetCornerRadiusAll(8);

        var buttonPressed = new StyleBoxFlat();
        buttonPressed.BgColor = new Color("2d2116");
        buttonPressed.BorderColor = new Color("d9ae58");
        buttonPressed.SetBorderWidthAll(1);
        buttonPressed.SetCornerRadiusAll(8);

        button.AddThemeStyleboxOverride("normal", buttonNormal);
        button.AddThemeStyleboxOverride("hover", buttonHover);
        button.AddThemeStyleboxOverride("pressed", buttonPressed);
        button.AddThemeStyleboxOverride("focus", buttonHover);

        return button;
    }

    private static Label MakeInfoLabel(string text)
    {
        var label = new Label();
        label.Text = text;
        label.AddThemeFontSizeOverride("font_size", 17);
        label.AddThemeColorOverride("font_color", new Color("f6e2bb"));
        label.AddThemeColorOverride("font_outline_color", new Color("2a1b11"));
        label.AddThemeConstantOverride("outline_size", 1);
        return label;
    }

    private static async void StartCartLoop()
    {
        for (int i = 0; i < 12000; i++)
        {
            var tree = Engine.GetMainLoop() as SceneTree;

            if (_panel == null || _line1 == null || _line2 == null || _line3 == null || _line4 == null || _itemsLabel == null)
                return;

            if (tree?.CurrentScene == null)
            {
                _panel.Visible = false;
                ClearCartVisuals();
            }
            else
            {
                var merchantRoom = FindNodeByName(tree.CurrentScene, "MerchantRoom");
                var inventory = merchantRoom != null ? FindNodeByName(merchantRoom, "Inventory") : null;

                if (merchantRoom != null && inventory != null)
                {
                    _panel.Visible = true;

                    RefreshMerchantItems(inventory);

                    int gold = ReadCurrentGold(tree.CurrentScene);
                    int total = CalculateTotal();
                    int remain = gold - total;

                    _line1.Text = $"当前金币：{gold}";
                    _line2.Text = $"预购数量：{_selected.Count}";
                    _line3.Text = $"预购总价：{total}";
                    _line4.Text = remain >= 0 ? $"购买后剩余：{remain}" : $"还差金币：{-remain}";
                    _itemsLabel.Text = BuildItemsText();

                    RefreshSelectionVisuals();
                    UpdatePanelWidth();
                }
                else
                {
                    _panel.Visible = false;
                    ClearCartVisuals();
                }
            }

            await Task.Delay(120);
        }
    }

    private static void UpdatePanelWidth()
    {
        if (_panel == null)
            return;

        float targetWidth = PanelMinWidth;

        if (_selected.Count > 0)
        {
            int longest = 0;
            foreach (var key in _selected)
            {
                if (_items.TryGetValue(key, out var info))
                {
                    int len = $"{info.DisplayName}  {info.Cost}".Length;
                    if (len > longest)
                        longest = len;
                }
            }

            float extraWidth = Mathf.Clamp((longest - 12) * 6.0f, 0f, PanelMaxWidth - PanelMinWidth);
            targetWidth = PanelMinWidth + extraWidth;
        }

        float left = _panel.OffsetLeft;
        _panel.OffsetRight = left + targetWidth;
        _panel.OffsetBottom = _panel.OffsetTop + PanelHeight;
    }

    private static void RefreshMerchantItems(Node inventory)
    {
        var latest = new Dictionary<string, MerchantItemInfo>();
        CollectMerchantItems(inventory, latest);

        var validKeys = new HashSet<string>(latest.Keys);
        var removeKeys = new List<string>();

        foreach (var key in _selected)
        {
            if (!validKeys.Contains(key))
                removeKeys.Add(key);
        }

        foreach (var key in removeKeys)
            _selected.Remove(key);

        _items.Clear();
        foreach (var pair in latest)
            _items[pair.Key] = pair.Value;
    }

    private static void CollectMerchantItems(Node node, Dictionary<string, MerchantItemInfo> output)
    {
        string typeName = node.GetType().Name;
        bool isItem =
            typeName == "NMerchantCard" ||
            typeName == "NMerchantRelic" ||
            typeName == "NMerchantPotion" ||
            typeName == "NMerchantCardRemoval";

        if (isItem)
        {
            string key = node.GetPath().ToString();
            int cost = ReadCost(node);
            string displayName = ReadDisplayName(node, typeName);
            var hitbox = FindNodeByName(node, "Hitbox") as Control;

            if (cost > 0 && hitbox != null)
            {
                output[key] = new MerchantItemInfo
                {
                    Key = key,
                    DisplayName = displayName,
                    Cost = cost,
                    Hitbox = hitbox,
                    ItemNode = node,
                    CostLabel = FindNodeByName(node, "CostLabel"),
                    TypeName = typeName
                };

                EnsureClickConnected(key, hitbox);
            }
        }

        foreach (Node child in node.GetChildren())
            CollectMerchantItems(child, output);
    }

    private static void EnsureClickConnected(string key, Control hitbox)
    {
        string signalKey = key + "::guiinput";
        if (_connected.Contains(signalKey))
            return;

        _connected.Add(signalKey);

        hitbox.Connect(
            Control.SignalName.GuiInput,
            Callable.From<InputEvent>((evt) => OnHitboxGuiInput(key, evt))
        );
    }

    private static void OnHitboxGuiInput(string key, InputEvent evt)
    {
        if (evt is not InputEventMouseButton mouseEvent)
            return;

        if (!mouseEvent.Pressed)
            return;

        if (mouseEvent.ButtonIndex == MouseButton.Right)
        {
            if (_selected.Contains(key))
                _selected.Remove(key);
            else
                _selected.Add(key);

            return;
        }

        if (mouseEvent.ButtonIndex == MouseButton.Left)
        {
            if (_selected.Contains(key))
                _selected.Remove(key);
        }
    }

    private static void RefreshSelectionVisuals()
    {
        foreach (var pair in _items)
        {
            bool selected = _selected.Contains(pair.Key);
            ApplyVisual(pair.Value, selected);
        }
    }

    private static void ApplyVisual(MerchantItemInfo info, bool selected)
    {
        Color itemColor = selected ? new Color(1.00f, 0.76f, 0.08f, 1.0f) : new Color(1f, 1f, 1f, 1f);
        Color costColor = selected ? new Color(1.00f, 0.45f, 0.02f, 1.0f) : new Color(1f, 1f, 1f, 1f);
        Color hitboxColor = selected ? new Color(1.00f, 0.88f, 0.45f, 1.0f) : new Color(1f, 1f, 1f, 1f);

        if (info.ItemNode is CanvasItem itemCanvas)
            itemCanvas.Modulate = itemColor;

        if (info.CostLabel is CanvasItem costCanvas)
            costCanvas.Modulate = costColor;

        if (info.Hitbox is CanvasItem hitboxCanvas)
            hitboxCanvas.Modulate = hitboxColor;
    }

    private static void ClearCartVisuals()
    {
        foreach (var pair in _items)
            ResetVisual(pair.Value);

        _items.Clear();
        _selected.Clear();
    }

    private static void ResetVisual(MerchantItemInfo info)
    {
        if (info.ItemNode is CanvasItem itemCanvas)
            itemCanvas.Modulate = new Color(1f, 1f, 1f, 1f);

        if (info.CostLabel is CanvasItem costCanvas)
            costCanvas.Modulate = new Color(1f, 1f, 1f, 1f);

        if (info.Hitbox is CanvasItem hitboxCanvas)
            hitboxCanvas.Modulate = new Color(1f, 1f, 1f, 1f);
    }

    private static void ClearSelectionsOnly()
    {
        foreach (var pair in _items)
            ResetVisual(pair.Value);

        _selected.Clear();
        UpdatePanelWidth();
    }

    private static int ReadCurrentGold(Node root)
    {
        var goldLabel = FindNodeByName(root, "GoldLabel");
        if (goldLabel == null)
            return 0;

        string text = "";

        try
        {
            text = goldLabel.Get("text").ToString();
        }
        catch
        {
            text = "";
        }

        return ExtractInt(text);
    }

    private static int ReadCost(Node itemNode)
    {
        var costLabel = FindNodeByName(itemNode, "CostLabel");
        if (costLabel == null)
            return 0;

        string text = "";

        try
        {
            text = costLabel.Get("text").ToString();
        }
        catch
        {
            text = "";
        }

        return ExtractInt(text);
    }

    private static int ExtractInt(string text)
    {
        int result = 0;

        foreach (char c in text)
        {
            if (char.IsDigit(c))
                result = result * 10 + (c - '0');
        }

        return result;
    }

    private static int CalculateTotal()
    {
        int total = 0;

        foreach (var key in _selected)
        {
            if (_items.TryGetValue(key, out var info))
                total += info.Cost;
        }

        return total;
    }

    private static string BuildItemsText()
    {
        if (_selected.Count == 0)
            return "还没有预购商品";

        var sb = new StringBuilder();

        foreach (var key in _selected)
        {
            if (_items.TryGetValue(key, out var info))
                sb.AppendLine($"【已预购】{info.DisplayName}  {info.Cost}");
        }

        return sb.ToString().TrimEnd();
    }

    private static string ReadDisplayName(Node itemNode, string typeName)
    {
        if (typeName == "NMerchantCardRemoval")
            return "移除卡牌";

        var titleLabel = FindNodeByName(itemNode, "TitleLabel");
        if (titleLabel != null)
        {
            try
            {
                string text = titleLabel.Get("text").ToString();
                if (!string.IsNullOrWhiteSpace(text))
                    return text;
            }
            catch
            {
            }
        }

        if (typeName == "NMerchantRelic")
        {
            var relicNode = FindFirstNodeByPrefix(itemNode, "NRelic-");
            if (relicNode != null)
                return relicNode.Name.ToString().Replace("NRelic-", "");
        }

        if (typeName == "NMerchantPotion")
            return itemNode.Name.ToString();

        return itemNode.Name.ToString();
    }

    private static void OnPanelGuiInput(InputEvent evt)
    {
        if (_panel == null)
            return;

        if (evt is InputEventMouseButton mouseButton && mouseButton.ButtonIndex == MouseButton.Left)
        {
            if (mouseButton.Pressed)
            {
                _dragging = true;
                _dragOffset = mouseButton.GlobalPosition - new Vector2(_panel.OffsetLeft, _panel.OffsetTop);
            }
            else
            {
                _dragging = false;
            }
        }

        if (evt is InputEventMouseMotion mouseMotion && _dragging)
        {
            MovePanel(mouseMotion.GlobalPosition - _dragOffset);
        }
    }

    private static void MovePanel(Vector2 newTopLeft)
    {
        if (_panel == null)
            return;

        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree?.Root == null)
            return;

        Vector2 viewportSize = tree.Root.GetViewport().GetVisibleRect().Size;
        float width = _panel.OffsetRight - _panel.OffsetLeft;
        float height = _panel.OffsetBottom - _panel.OffsetTop;

        float left = Mathf.Clamp(newTopLeft.X, 8, viewportSize.X - width - 8);
        float top = Mathf.Clamp(newTopLeft.Y, 8, viewportSize.Y - height - 8);

        _panel.OffsetLeft = left;
        _panel.OffsetRight = left + width;
        _panel.OffsetTop = top;
        _panel.OffsetBottom = top + height;
    }

    private static Node? FindNodeByName(Node node, string name)
    {
        if (node.Name.ToString() == name)
            return node;

        foreach (Node child in node.GetChildren())
        {
            var result = FindNodeByName(child, name);
            if (result != null)
                return result;
        }

        return null;
    }

    private static Node? FindFirstNodeByPrefix(Node node, string prefix)
    {
        if (node.Name.ToString().StartsWith(prefix))
            return node;

        foreach (Node child in node.GetChildren())
        {
            var result = FindFirstNodeByPrefix(child, prefix);
            if (result != null)
                return result;
        }

        return null;
    }

    private class MerchantItemInfo
    {
        public string Key { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public int Cost { get; set; }
        public Control Hitbox { get; set; } = null!;
        public Node ItemNode { get; set; } = null!;
        public Node? CostLabel { get; set; }
        public string TypeName { get; set; } = "";
    }
}