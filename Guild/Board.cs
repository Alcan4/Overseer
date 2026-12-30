using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Overseer.Guild;

/// <summary>An empty window in the game's looks, and what goes on it. Everything is placed by its top left corner, from the window's.</summary>
internal sealed class Board
{
    public static readonly Color Picked = new(1f, 0.75f, 0.3f), Plain = Color.white, Off = new(0.5f, 0.5f, 0.5f), Heading = new(1f, 0.63f, 0.24f);

    public readonly GameObject Root;
    private readonly GameObject screen;
    private readonly TMP_FontAsset font;
    private readonly Material fontMaterial;
    private readonly Sprite? buttonSprite;
    private readonly Func<bool> ready;
    private readonly Action clicked;

    /// <param name="ready">Whether clicks count now.</param>
    /// <param name="clicked">After each click that did.</param>
    public Board(string name, float wide, float high, Func<bool> ready, Action clicked)
    {
        this.ready = ready;
        this.clicked = clicked;
        InventoryGui game = InventoryGui.instance;
        font = game.m_recipeName.font;
        fontMaterial = game.m_recipeName.fontSharedMaterial;
        buttonSprite = game.m_craftButton.GetComponent<Image>() is { } image && image != null ? image.sprite : null;
        // A canvas of its own, over the HUD: each of the game's screens has its own too, and what lies beside them isn't drawn.
        screen = new GameObject(name + " screen", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GuiScaler), typeof(GraphicRaycaster));
        screen.SetActive(false);
        screen.layer = game.gameObject.layer;
        Canvas canvas = screen.GetComponent<Canvas>(), like = game.m_inventoryRoot.GetComponentInParent<Canvas>(true);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = like != null ? like.rootCanvas.sortingOrder + 1 : 1;
        canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
        Root = new GameObject(name, typeof(RectTransform), typeof(Image));
        Root.SetActive(false);
        Root.transform.SetParent(screen.transform, false);
        Root.layer = screen.layer;
        var frame = (RectTransform)Root.transform;
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
        frame.sizeDelta = new Vector2(wide, high);
        Image back = Root.GetComponent<Image>();
        // The wooden board of the player's inventory; a dark plate should another mod have changed that.
        Image? board = game.m_player != null && game.m_player.Find("Bkg") is { } bkg && bkg != null ? bkg.GetComponent<Image>() : null;
        if (board != null && board.sprite != null)
        {
            back.sprite = board.sprite;
            back.type = board.type;
            back.material = board.material;
            back.color = board.color;
        }
        else back.color = new Color(0.12f, 0.09f, 0.06f, 0.97f);
    }

    public void Remove()
    {
        if (screen != null) UnityEngine.Object.Destroy(screen);
    }

    public void Show(bool on)
    {
        if (Root == null) return;
        screen.SetActive(on);
        Root.SetActive(on);
    }

    public TMP_Text Head(string text, float x, float y, float w, Transform? parent = null)
    {
        TMP_Text head = Label(text, x, y, w, 26f, 18f, TextAlignmentOptions.Left, parent);
        head.color = Heading;
        return head;
    }

    /// <summary>For things that are shown and hidden together; places on it still count from the window's corner.</summary>
    public GameObject Group(Transform? parent = null)
    {
        var made = new GameObject("group", typeof(RectTransform));
        Place(made, parent != null ? parent : Root.transform, 0f, 0f, 0f, 0f);
        return made;
    }

    private RectTransform Place(GameObject what, Transform parent, float x, float y, float w, float h)
    {
        what.layer = Root.layer;
        var rect = (RectTransform)what.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        return rect;
    }

    public TMP_Text Label(string text, float x, float y, float w, float h, float size, TextAlignmentOptions align, Transform? parent = null)
    {
        var made = new GameObject("text", typeof(RectTransform));
        Place(made, parent != null ? parent : Root.transform, x, y, w, h);
        TextMeshProUGUI label = made.AddComponent<TextMeshProUGUI>();
        label.fontSize = size; // first: a text without a size takes all the defaults once it is shown, also the largest size
        label.textWrappingMode = TextWrappingModes.Normal;
        label.font = font;
        label.fontSharedMaterial = fontMaterial;
        label.fontSizeMax = size;
        label.fontSizeMin = 9f;
        label.enableAutoSizing = true;
        label.alignment = align;
        label.raycastTarget = false;
        label.text = Localization.instance.Localize(text);
        return label;
    }

    public (Button button, TMP_Text text) Press(float x, float y, float w, float h, Action what, Transform? parent = null)
    {
        var made = new GameObject("button", typeof(RectTransform), typeof(Image), typeof(Button));
        Place(made, parent != null ? parent : Root.transform, x, y, w, h);
        Image image = made.GetComponent<Image>();
        image.sprite = buttonSprite;
        image.type = Image.Type.Sliced;
        if (buttonSprite == null) image.color = new Color(0.3f, 0.22f, 0.14f);
        Button button = made.GetComponent<Button>();
        button.targetGraphic = image;
        Navigation none = button.navigation;
        none.mode = Navigation.Mode.None;
        button.navigation = none;
        button.onClick.AddListener(() =>
        {
            if (!ready()) return;
            what();
            clicked();
        });
        return (button, Label("", 4f, 2f, w - 8f, h - 4f, 15f, TextAlignmentOptions.Center, made.transform));
    }

    public static void Set(TMP_Text text, string to, Color color)
    {
        if (text.text != to) text.text = to;
        if (text.color != color) text.color = color;
    }

    /// <summary>The player walked away, opened something else or died.</summary>
    public static bool Leave(Vector3 from, float reach)
    {
        Player me = Player.m_localPlayer;
        return me == null || me.IsDead() || me.InCutscene() || InventoryGui.IsVisible() || Minimap.IsOpen() || Menu.IsVisible() || (from - me.transform.position).sqrMagnitude > reach * reach;
    }

    /// <summary>A key that closes windows was pressed, and not while writing.</summary>
    public static bool Closes()
    {
        if (Chat.instance != null && Chat.instance.HasFocus() || Console.IsVisible()) return false;
        if (!ZInput.GetKeyDown(KeyCode.Escape) && !ZInput.GetButtonDown("Use") && !ZInput.GetButtonDown("JoyButtonB")) return false;
        ZInput.ResetButtonStatus("JoyButtonB");
        return true;
    }
}
