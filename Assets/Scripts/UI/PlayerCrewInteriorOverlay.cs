using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class PlayerCrewInteriorOverlay : MonoBehaviour
{
    public static bool IsInputCaptured { get; private set; }

    [Header("Refs")]
    [SerializeField] private ModuleManager moduleManager;
    [SerializeField] private PlayerCrewManager crewManager;

    [Header("Toggle")]
    [SerializeField] private KeyCode toggleKey = KeyCode.Tab;
    [SerializeField] private bool buildOnAwake = true;
    [SerializeField] private bool startVisible = false;
    [SerializeField] private int sortingOrder = 15000;
    [SerializeField] private Vector2 crewPopupPivot   = new Vector2(1f, 1f);
    [SerializeField] private Vector2 modulePopupPivot = new Vector2(1f, 1f);

    [Header("Slow Motion (GTA 무기 선택창처럼)")]
    [Tooltip("창이 열려 있는 동안 게임 속도 (0.1 = 10배 느리게). 1이면 끔")]
    [SerializeField, Range(0.02f, 1f)] private float slowMoScale = 0.1f;
    [Tooltip("느려지거나 원래대로 돌아오는 데 걸리는 시간(실제 초)")]
    [SerializeField] private float slowMoRamp = 0.25f;

    [Header("Layout")]
    [SerializeField] private Vector2 panelSize = new Vector2(920f, 520f);
    [SerializeField, Range(0.35f, 1.00f)] private float panelWidthRatio = 0.96f;
    [SerializeField, Range(0.30f, 1.00f)] private float panelHeightRatio = 0.90f;
    [SerializeField] private Vector2 minPanelSize = new Vector2(900f, 520f);
    [SerializeField] private Vector2 maxPanelSize = new Vector2(2200f, 1400f);
    [SerializeField] private float actionPanelHeight = 118f;

    [Header("Style")]
    [SerializeField] private Color backdropColor = new Color(0f, 0f, 0f, 0.38f);
    [SerializeField] private Color panelColor = new Color(0.05f, 0.06f, 0.08f, 0.90f);
    [SerializeField] private Color borderColor = new Color(0.78f, 0.82f, 0.88f, 0.26f);
    [SerializeField] private Color dividerColor = new Color(0.80f, 0.84f, 0.90f, 0.20f);
    [SerializeField] private Color titleColor = new Color(0.94f, 0.96f, 0.98f, 0.96f);
    [SerializeField] private Color labelColor = new Color(0.72f, 0.76f, 0.82f, 0.88f);
    [SerializeField] private Color normalColor = new Color(0.74f, 0.88f, 0.84f, 1f);
    [SerializeField] private Color damagedColor = new Color(0.98f, 0.78f, 0.36f, 1f);
    [SerializeField] private Color destroyedColor = new Color(0.92f, 0.32f, 0.26f, 1f);
    [SerializeField] private Color emptyColor = new Color(0.44f, 0.48f, 0.53f, 0.85f);
    [SerializeField] private Color fireColor = new Color(1.0f, 0.3f, 0.15f, 1f);

    private GameObject overlayRoot;
    private RectTransform mainPanelRect;
    private Canvas mainCanvas;
    private Font builtinFont;
    private ModuleDamageController[] cachedModules;
    private int lastScreenWidth;
    private int lastScreenHeight;

    private TankXRayViewer xrayViewer;
    private bool slowMoOwned;            // 이 창이 timeScale을 바꾸고 있는 중인지
    private float baseFixedDelta = -1f;  // 원래 물리 간격 (느려질 때 같이 줄여 움직임이 끊기지 않게)   // 가운데 3D 엑스레이 (회전·확대, 부품 실시간 상태)

    private readonly List<CrewRow> crewRows = new List<CrewRow>();
    private readonly List<ModuleRowUI> damagedRows = new List<ModuleRowUI>();
    private readonly List<ModuleRowUI> destroyedRows = new List<ModuleRowUI>();

    // Action panel
    private Text actionTitleText;
    private Text selectionText;
    private Button suppressDriverButton;
    private Button suppressGunnerButton;
    private Button suppressLoaderButton;
    private Button suppressMGButton;
    private GameObject suppressionButtonsRow;

    // Crew swap popup
    private GameObject crewPopupPanel;
    private RectTransform crewPopupRect;
    private ModuleType popupCrewType = ModuleType.Commander; // Commander = none

    // Module repair popup
    private GameObject modulePopupPanel;
    private RectTransform modulePopupRect;
    private ModuleDamageController popupModule = null;

    private sealed class CrewRow
    {
        public ModuleType type;
        public int indexWithinType;
        public Button button;
        public Text labelText;
        public Text valueText;
        public RectTransform rowRect;
    }

    private sealed class ModuleRowUI
    {
        public GameObject root;
        public Text text;
        public Image background;
        public ModuleDamageController module;
    }

    // ── Unity Lifecycle ─────────────────────────────────────────────

    private void Awake()
    {
        if (moduleManager == null) moduleManager = GetComponent<ModuleManager>();
        if (crewManager == null)   crewManager   = GetComponent<PlayerCrewManager>();

        CacheModules();

        if (buildOnAwake)
            BuildUI();
    }

    private void OnDestroy()
    {
        IsInputCaptured = false;
        DestroyOverlayRoot();
        if (slowMoOwned) { Time.timeScale = 1f; if (baseFixedDelta > 0f) Time.fixedDeltaTime = baseFixedDelta; slowMoOwned = false; }
    }

    private void Update()
    {
        if (Input.GetKeyDown(toggleKey) && !PauseMenuUI.IsOpen && Time.timeScale > 0f && !BossCutscene.Active && !IntroCutscene.Active)
            Toggle();

        UpdateSlowMo();

        if (overlayRoot != null && (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight))
        {
            bool wasVisible = overlayRoot.activeSelf;
            BuildUI();
            if (overlayRoot != null)
                overlayRoot.SetActive(wasVisible);
            IsInputCaptured = wasVisible;
            if (wasVisible && xrayViewer != null) xrayViewer.Open();
        }

        if (overlayRoot != null && overlayRoot.activeSelf)
        {
            // 팝업 외부 클릭 시 닫기
            if (Input.GetMouseButtonDown(0))
            {
                Camera cam = mainCanvas != null && mainCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? Camera.main : null;
                if (crewPopupPanel != null && crewPopupPanel.activeSelf
                    && !RectTransformUtility.RectangleContainsScreenPoint(crewPopupRect, Input.mousePosition, cam))
                    HideCrewPopup();
                if (modulePopupPanel != null && modulePopupPanel.activeSelf
                    && !RectTransformUtility.RectangleContainsScreenPoint(modulePopupRect, Input.mousePosition, cam))
                    HideModulePopup();
            }

            RefreshUI();
        }
    }

    // ── Build ────────────────────────────────────────────────────────

    [ContextMenu("Build Crew Interior UI")]
    public void BuildUI()
    {
        DestroyOverlayRoot();
        crewRows.Clear();
        damagedRows.Clear();
        destroyedRows.Clear();
        HideAllPopups();
        builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        GameObject root = new GameObject("PlayerCrewInteriorOverlayUI",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        overlayRoot = root;

        mainCanvas = root.GetComponent<Canvas>();
        mainCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        mainCanvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        RectTransform backdrop = CreateImageRect("Backdrop", root.transform, new Vector2(0.5f, 0.5f), Vector2.zero, backdropColor);
        backdrop.anchorMin = Vector2.zero;
        backdrop.anchorMax = Vector2.one;
        backdrop.offsetMin = Vector2.zero;
        backdrop.offsetMax = Vector2.zero;

        panelSize = GetResponsivePanelSize();
        lastScreenWidth  = Screen.width;
        lastScreenHeight = Screen.height;

        RectTransform panel = CreateImageRect("Panel", root.transform, new Vector2(0.5f, 0.5f), panelSize, panelColor);
        mainPanelRect = panel;
        AddOutline(panel.gameObject, borderColor, 1f);

        BuildBody(panel);      // 3D 뷰어가 맨 아래(창 전체), 그 위에 목록·지시 칸
        BuildHeader(panel);
        BuildCrewPopup(panel);
        BuildModulePopup(panel);

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        RefreshUI();

        overlayRoot.SetActive(startVisible);
        IsInputCaptured = startVisible;
    }

    private void BuildHeader(RectTransform panel)
    {
        Text title = CreateText("Title", panel, "전차 상태", 30, TextAnchor.MiddleCenter, titleColor);
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot     = new Vector2(0.5f, 1f);
        title.rectTransform.anchoredPosition = new Vector2(0f, -24f);
        title.rectTransform.sizeDelta = new Vector2(-40f, 34f);

        Text hint = CreateText("Hint", panel, "TAB 키로 닫기", 14, TextAnchor.MiddleCenter, labelColor);
        hint.rectTransform.anchorMin = new Vector2(0f, 1f);
        hint.rectTransform.anchorMax = new Vector2(1f, 1f);
        hint.rectTransform.pivot     = new Vector2(0.5f, 1f);
        hint.rectTransform.anchoredPosition = new Vector2(0f, -58f);
        hint.rectTransform.sizeDelta = new Vector2(-40f, 20f);

        RectTransform headerLine = CreateImageRect("HeaderLine", panel, new Vector2(0.5f, 1f), new Vector2(panelSize.x - 32f, 1f), dividerColor);
        headerLine.anchoredPosition = new Vector2(0f, -88f);
    }

    private void BuildBody(RectTransform panel)
    {
        // 3D 엑스레이 뷰어가 창 전체를 채움. 승무원·부품 목록과 지시 칸은 그 위에 얹은 반투명 칸.
        // 3D 안의 승무원·부품을 직접 클릭해도 자리 교대·화재 진압·수리를 지시할 수 있음
        GameObject viewerBox = new GameObject("XRayViewerBox", typeof(RectTransform));
        viewerBox.transform.SetParent(panel, false);
        RectTransform vb = viewerBox.GetComponent<RectTransform>();
        vb.anchorMin = Vector2.zero; vb.anchorMax = Vector2.one;
        vb.offsetMin = new Vector2(2f, 2f); vb.offsetMax = new Vector2(-2f, -2f);
        xrayViewer = TankXRayViewer.Create(vb, moduleManager, PartKo, builtinFont);
        xrayViewer.Clicked += OnViewerClicked;
        xrayViewer.LabelOf = ViewerLabel;
        xrayViewer.PulseOf = ViewerPulse;
        xrayViewer.HintOf  = ViewerHint;
        xrayViewer.SeatOf  = ViewerSeat;

        RectTransform crewColumn   = CreateOverlayColumn(panel, "승무원", new Vector2(0f, 1f), new Vector2(26f, -98f), 440f);
        RectTransform moduleColumn = CreateOverlayColumn(panel, "부품",   new Vector2(1f, 1f), new Vector2(-26f, -98f), 350f);

        BuildCrewColumn(crewColumn);
        BuildModuleColumn(moduleColumn);
        BuildActionPanel(panel);
    }

    /// <summary>3D 뷰 위에 얹는 반투명 목록 칸 (구석에 붙고, 내용 높이만큼만 차지)</summary>
    private RectTransform CreateOverlayColumn(Transform parent, string header, Vector2 corner, Vector2 offset, float width)
    {
        GameObject column = new GameObject(header + "Column", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
        column.transform.SetParent(parent, false);

        Image bg = column.GetComponent<Image>();
        bg.color = new Color(0.03f, 0.05f, 0.08f, 0.62f);
        bg.raycastTarget = false;          // 빈 곳은 뒤의 3D 뷰가 클릭·드래그를 받음

        RectTransform rect = column.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = corner;
        rect.anchoredPosition = offset;
        rect.sizeDelta = new Vector2(width, 0f);

        VerticalLayoutGroup vlg = column.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childForceExpandWidth  = true;
        vlg.childForceExpandHeight = false;
        vlg.childControlWidth  = true;
        vlg.childControlHeight = true;
        vlg.padding = new RectOffset(14, 14, 10, 12);

        ContentSizeFitter fitter = column.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit   = ContentSizeFitter.FitMode.PreferredSize;

        Text headerText = CreateText(header + "Header", rect, header, 22, TextAnchor.MiddleLeft, titleColor);
        headerText.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;
        return rect;
    }

    private void BuildCrewColumn(RectTransform column)
    {
        AddCrewRow(column, "전차장", ModuleType.Commander, 0);
        AddCrewRow(column, "포수",           ModuleType.Gunner,    0);
        AddCrewRow(column, "장전수",         ModuleType.Loader,    0);
        AddCrewRow(column, "조종수",         ModuleType.Driver,    0);
        AddCrewRow(column, "무전수",         ModuleType.MachineGunner, 0);
    }

    private void AddCrewRow(RectTransform parent, string label, ModuleType type, int indexWithinType)
    {
        GameObject row = new GameObject(label + "Row",
            typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup));
        row.transform.SetParent(parent, false);

        Image rowImage = row.GetComponent<Image>();
        rowImage.color = new Color(1f, 1f, 1f, 0.02f);
        rowImage.raycastTarget = true;

        Button rowButton = row.GetComponent<Button>();
        rowButton.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = rowButton.colors;
        cb.normalColor      = new Color(1f, 1f, 1f, 0.02f);
        cb.highlightedColor = new Color(1f, 1f, 1f, 0.08f);
        cb.pressedColor     = new Color(1f, 1f, 1f, 0.12f);
        cb.selectedColor    = new Color(1f, 1f, 1f, 0.10f);
        cb.disabledColor    = new Color(1f, 1f, 1f, 0.01f);
        rowButton.colors = cb;

        RectTransform rowRect    = row.GetComponent<RectTransform>();
        ModuleType    capturedType = type;
        rowButton.onClick.AddListener(() => OnCrewRowClicked(capturedType, rowRect));

        LayoutElement rowLayout = row.AddComponent<LayoutElement>();
        rowLayout.preferredHeight = 34f;

        HorizontalLayoutGroup hlg = row.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 16f;
        hlg.childAlignment       = TextAnchor.MiddleLeft;
        hlg.childForceExpandWidth  = false;
        hlg.childForceExpandHeight = true;
        hlg.childControlWidth  = true;
        hlg.childControlHeight = true;

        Text nameText = CreateText(label + "Name", row.transform, label, 21, TextAnchor.MiddleLeft, titleColor);
        LayoutElement nameLayout = nameText.gameObject.AddComponent<LayoutElement>();
        nameLayout.flexibleWidth = 1f;
        nameLayout.minWidth      = 120f;

        Text valueText = CreateText(label + "Value", row.transform, "정상", 19, TextAnchor.MiddleRight, normalColor);
        valueText.horizontalOverflow = HorizontalWrapMode.Overflow;
        valueText.verticalOverflow   = VerticalWrapMode.Truncate;
        LayoutElement valueLayout = valueText.gameObject.AddComponent<LayoutElement>();
        valueLayout.preferredWidth = 220f;

        AddDividerLine(parent, label + "Line");

        crewRows.Add(new CrewRow
        {
            type             = type,
            indexWithinType  = indexWithinType,
            button           = rowButton,
            labelText        = nameText,
            valueText        = valueText,
            rowRect          = rowRect
        });
    }

    private void AddDividerLine(RectTransform parent, string name)
    {
        GameObject line = new GameObject(name, typeof(RectTransform), typeof(Image));
        line.transform.SetParent(parent, false);
        line.GetComponent<Image>().color = dividerColor;
        LayoutElement lineLayout = line.AddComponent<LayoutElement>();
        lineLayout.preferredHeight = 1f;
    }

    private void BuildModuleColumn(RectTransform column)
    {
        AddSectionHeader(column, "손상",   damagedColor);
        for (int i = 0; i < 6; i++)
            damagedRows.Add(AddModuleRow(column, "DamagedRow" + i));

        AddSpacer(column, 10f);
        AddSectionHeader(column, "파괴", destroyedColor);
        for (int i = 0; i < 6; i++)
            destroyedRows.Add(AddModuleRow(column, "DestroyedRow" + i));
    }

    private void AddSectionHeader(RectTransform parent, string title, Color color)
    {
        Text header = CreateText(title + "Header", parent, title, 20, TextAnchor.MiddleLeft, color);
        header.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
    }

    private ModuleRowUI AddModuleRow(RectTransform parent, string name)
    {
        GameObject rowRoot = new GameObject(name,
            typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(ModuleRowClickHandler));
        rowRoot.transform.SetParent(parent, false);

        Image bg = rowRoot.GetComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, 0.015f);
        bg.raycastTarget = true;

        rowRoot.GetComponent<LayoutElement>().preferredHeight = 24f;

        Text rowText = CreateText(name + "Text", rowRoot.transform, string.Empty, 18, TextAnchor.MiddleLeft, labelColor);
        rowText.rectTransform.anchorMin  = Vector2.zero;
        rowText.rectTransform.anchorMax  = Vector2.one;
        rowText.rectTransform.offsetMin  = new Vector2(8f, 0f);
        rowText.rectTransform.offsetMax  = new Vector2(-8f, 0f);
        rowText.horizontalOverflow = HorizontalWrapMode.Overflow;
        rowText.verticalOverflow   = VerticalWrapMode.Truncate;

        ModuleRowUI rowUi = new ModuleRowUI { root = rowRoot, text = rowText, background = bg, module = null };
        rowRoot.GetComponent<ModuleRowClickHandler>().OnClicked = btn => OnModuleRowClicked(rowUi, btn);

        return rowUi;
    }

    private void AddSpacer(RectTransform parent, float height)
    {
        GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
        spacer.transform.SetParent(parent, false);
        spacer.AddComponent<LayoutElement>().preferredHeight = height;
    }

    private void BuildActionPanel(RectTransform panel)
    {
        GameObject footer = new GameObject("ActionPanel",
            typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
        footer.transform.SetParent(panel, false);

        RectTransform footerRect = footer.GetComponent<RectTransform>();
        footerRect.anchorMin         = new Vector2(0.5f, 0f);
        footerRect.anchorMax         = new Vector2(0.5f, 0f);
        footerRect.pivot             = new Vector2(0.5f, 0f);
        footerRect.anchoredPosition  = new Vector2(0f, 18f);
        footerRect.sizeDelta         = new Vector2(Mathf.Min(980f, panelSize.x - 72f), actionPanelHeight);   // 양옆은 3D 뷰의 범례·버튼 자리

        footer.GetComponent<Image>().color = new Color(0.03f, 0.05f, 0.08f, 0.62f);
        footer.GetComponent<Image>().raycastTarget = false;

        VerticalLayoutGroup footerLayout = footer.GetComponent<VerticalLayoutGroup>();
        footerLayout.padding              = new RectOffset(18, 18, 12, 12);
        footerLayout.spacing              = 12f;
        footerLayout.childAlignment       = TextAnchor.UpperLeft;
        footerLayout.childControlHeight   = true;
        footerLayout.childControlWidth    = true;
        footerLayout.childForceExpandWidth  = true;
        footerLayout.childForceExpandHeight = false;

        actionTitleText = CreateText("ActionTitle", footer.transform, "상태", 16, TextAnchor.MiddleLeft, titleColor);
        actionTitleText.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

        selectionText = CreateText("SelectionText", footer.transform,
            "승무원을 클릭하면 자리 교대, 부품을 클릭하면 수리합니다.", 18, TextAnchor.MiddleLeft, labelColor);
        selectionText.gameObject.AddComponent<LayoutElement>().preferredHeight = 24f;

        // 화재 진압 버튼 행
        suppressionButtonsRow = new GameObject("SuppressionButtons",
            typeof(RectTransform), typeof(HorizontalLayoutGroup));
        suppressionButtonsRow.transform.SetParent(footer.transform, false);

        HorizontalLayoutGroup suppressLayout = suppressionButtonsRow.GetComponent<HorizontalLayoutGroup>();
        suppressLayout.spacing              = 26f;
        suppressLayout.childAlignment       = TextAnchor.MiddleLeft;
        suppressLayout.childControlHeight   = true;
        suppressLayout.childControlWidth    = false;
        suppressLayout.childForceExpandWidth  = false;
        suppressLayout.childForceExpandHeight = false;
        suppressionButtonsRow.AddComponent<LayoutElement>().preferredHeight = 40f;

        suppressDriverButton = CreateSuppressionButton(suppressionButtonsRow.transform, "조종수", ModuleType.Driver);
        suppressGunnerButton = CreateSuppressionButton(suppressionButtonsRow.transform, "포수",   ModuleType.Gunner);
        suppressLoaderButton = CreateSuppressionButton(suppressionButtonsRow.transform, "장전수", ModuleType.Loader);
        suppressMGButton     = CreateSuppressionButton(suppressionButtonsRow.transform, "무전수", ModuleType.MachineGunner);

        suppressionButtonsRow.SetActive(false);
    }

    private void BuildCrewPopup(RectTransform panel)
    {
        crewPopupPanel = BuildPopupBase(panel, "CrewPopupPanel", 220f, crewPopupPivot);
        crewPopupRect  = crewPopupPanel.GetComponent<RectTransform>();
        crewPopupPanel.SetActive(false);
    }

    private void BuildModulePopup(RectTransform panel)
    {
        modulePopupPanel = BuildPopupBase(panel, "ModulePopupPanel", 260f, modulePopupPivot);
        modulePopupRect  = modulePopupPanel.GetComponent<RectTransform>();
        modulePopupPanel.SetActive(false);
    }

    private GameObject BuildPopupBase(RectTransform panel, string name, float width, Vector2 pivot)
    {
        GameObject popup = new GameObject(name,
            typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
        popup.transform.SetParent(panel, false);

        Image bg = popup.GetComponent<Image>();
        bg.color = new Color(0.08f, 0.10f, 0.13f, 0.97f);
        bg.raycastTarget = true;
        AddOutline(popup, borderColor, 1f);

        VerticalLayoutGroup vlg = popup.GetComponent<VerticalLayoutGroup>();
        vlg.padding              = new RectOffset(6, 6, 6, 6);
        vlg.spacing              = 4f;
        vlg.childAlignment       = TextAnchor.UpperLeft;
        vlg.childControlWidth    = true;
        vlg.childControlHeight   = true;
        vlg.childForceExpandWidth  = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter fitter = popup.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit   = ContentSizeFitter.FitMode.PreferredSize;

        RectTransform rect = popup.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(width, 0f);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.zero;
        rect.pivot     = pivot;

        return popup;
    }

    // ── Popup ─────────────────────────────────────────────────────

    private void OnCrewRowClicked(ModuleType crewType, RectTransform anchor)
    {
        if (crewType == ModuleType.Commander && (crewManager == null || !crewManager.CanUseMedkit(crewType))) return;

        // 같은 크루 다시 클릭 → 닫기
        if (crewPopupPanel != null && crewPopupPanel.activeSelf && popupCrewType == crewType)
        {
            HideCrewPopup();
            return;
        }

        var options = BuildCrewOptions(crewType);
        if (options.Count == 0) { HideCrewPopup(); return; }

        popupCrewType = crewType;
        ShowPopupAt(crewPopupPanel, crewPopupRect, anchor, options, openRight: true);    // 왼쪽 목록 → 줄 오른쪽에
    }

    private void OnModuleRowClicked(ModuleRowUI row, PointerEventData.InputButton button)
    {
        if (row?.module == null || button != PointerEventData.InputButton.Left) return;

        ModuleDamageController module = row.module;

        // 같은 모듈 다시 클릭 → 닫기
        if (modulePopupPanel != null && modulePopupPanel.activeSelf && popupModule == module)
        {
            HideModulePopup();
            return;
        }

        var options = BuildRepairOptions(module);
        if (options.Count == 0) { HideModulePopup(); return; }

        popupModule = module;
        ShowPopupAt(modulePopupPanel, modulePopupRect, row.root.GetComponent<RectTransform>(), options, openRight: false);   // 오른쪽 목록 → 줄 왼쪽에
    }

    /// <summary>승무원에게 내릴 수 있는 지시: (불이 났으면) 화재 진압, 갈 수 있는 자리로 교대</summary>
    private List<(string, UnityEngine.Events.UnityAction)> BuildCrewOptions(ModuleType crewType)
    {
        var options = new List<(string, UnityEngine.Events.UnityAction)>();
        if (crewManager == null) return options;

        // 구급상자 (부상자만, 전차장 포함)
        if (crewManager.CanUseMedkit(crewType))
            options.Add(($"치료하기 (구급상자 {crewManager.MedkitsLeft}/{crewManager.MaxMedkits})", () => { crewManager.UseMedkit(crewType); HideAllPopups(); }));
        if (crewType == ModuleType.Commander) return options;

        if (moduleManager != null && moduleManager.IsOnFire && crewManager.CanAssignFireSuppression(crewType))
            options.Add(("화재 진압", () => { crewManager.StartFireSuppression(crewType); HideAllPopups(); }));

        ModuleType[] targets = crewManager.GetAvailablePlayerSwapTargets(crewType);
        if (targets != null)
            foreach (ModuleType seat in targets)
            {
                ModuleType capturedSeat = seat;
                options.Add(($"→ {GetSeatDisplayName(seat)} 자리로", () =>
                {
                    crewManager.StartPlayerCrewMove(crewType, capturedSeat);
                    HideAllPopups();
                }));
            }
        return options;
    }

    /// <summary>부품을 수리하러 보낼 수 있는 승무원 목록</summary>
    private List<(string, UnityEngine.Events.UnityAction)> BuildRepairOptions(ModuleDamageController module)
    {
        var options = new List<(string, UnityEngine.Events.UnityAction)>();
        if (crewManager == null || module == null) return options;

        ModuleType[] crewTypes = { ModuleType.Driver, ModuleType.Gunner, ModuleType.Loader, ModuleType.MachineGunner };
        foreach (ModuleType crew in crewTypes)
        {
            if (!crewManager.CanAssignRepairCrew(crew, module)) continue;
            float dur = crewManager.GetRepairDuration(module);
            ModuleType capturedCrew = crew;
            ModuleType assignedSeat = crewManager.GetAssignedSeatForCrew(crew);
            string roleLabel = (assignedSeat != ModuleType.Commander)
                ? GetSeatDisplayName(assignedSeat)
                : GetSeatDisplayName(crew);
            options.Add(($"{roleLabel} 수리 배치 ({dur:0.0}초)", () =>
            {
                crewManager.StartPlayerRepair(capturedCrew, module);
                HideAllPopups();
            }));
        }
        return options;
    }

    // ── 3D 뷰에서 직접 지시 ─────────────────────────────────────

    /// <summary>3D 뷰에서 승무원·부품을 클릭: 그 자리(커서 옆)에 지시 메뉴를 띄움. 빈 곳을 클릭하면 메뉴만 닫음</summary>
    private void OnViewerClicked(ModuleDamageController module, bool crew, Vector2 screenPos)
    {
        HideAllPopups();
        if (module == null || crewManager == null) return;

        if (crew)
        {
            if (module.State == ModuleState.Destroyed) return;
            var options = BuildCrewOptions(module.Type);
            if (options.Count == 0) return;
            popupCrewType = module.Type;
            ShowPopupAtScreen(crewPopupPanel, crewPopupRect, screenPos, options);
        }
        else
        {
            var options = BuildRepairOptions(module);
            if (options.Count == 0) return;
            popupModule = module;
            ShowPopupAtScreen(modulePopupPanel, modulePopupRect, screenPos, options);
        }
    }

    private void ShowPopupAtScreen(GameObject panel, RectTransform rect, Vector2 screenPos, List<(string label, UnityEngine.Events.UnityAction action)> options)
    {
        if (panel == null || mainPanelRect == null) return;
        for (int i = panel.transform.childCount - 1; i >= 0; i--)
            DestroyImmediate(panel.transform.GetChild(i).gameObject);
        foreach (var (label, action) in options)
            AddPopupButton(panel, label, action);

        RectTransformUtility.ScreenPointToLocalPointInRectangle(mainPanelRect, screenPos, null, out Vector2 lp);
        rect.pivot = new Vector2(0f, 1f);                       // 커서 오른쪽 아래로 펼침
        Vector2 pos = lp + panelSize * 0.5f + new Vector2(16f, -8f);
        pos.x = Mathf.Min(pos.x, panelSize.x - rect.sizeDelta.x - 10f);
        pos.y = Mathf.Max(pos.y, 40f + options.Count * 34f);
        rect.anchoredPosition = pos;
        panel.SetActive(true);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
    }

    /// <summary>3D 위 이름표: 승무원은 늘, 부품은 손상·파괴됐을 때만</summary>
    private string ViewerLabel(ModuleDamageController m, bool crew)
    {
        if (m == null) return null;
        if (crew)
        {
            string name = GetSeatDisplayName(m.Type);
            if (m.Type == ModuleType.Commander) return name;
            if (m.State == ModuleState.Destroyed) return $"<color=#9a9a9a>{name} 사망</color>";
            if (crewManager != null)
            {
                if (crewManager.IsPlayerRepairInProgress && crewManager.RepairingCrewType == m.Type)
                    return $"<color=#ffc94a>{name} · 수리 중 {crewManager.PlayerRepairSecondsRemaining:0.0}초</color>";
                if (crewManager.IsPlayerSuppressionInProgress && crewManager.SuppressingCrewType == m.Type)
                    return $"<color=#ff6a3a>{name} · 소화 중 {crewManager.PlayerSuppressionSecondsRemaining:0.0}초</color>";
                if (crewManager.IsPlayerSwapInProgress && crewManager.MovingCrewType == m.Type)
                    return $"<color=#ffc94a>{name} · 이동 중</color>";
            }
            // 다른 자리를 맡고 있으면 그 임무를 함께 표시
            ModuleType duty = crewManager != null ? crewManager.GetAssignedSeatForCrew(m.Type) : ModuleType.Commander;
            if (duty != ModuleType.Commander && duty != m.Type) name = $"{name} → {GetSeatDisplayName(duty)} 임무";
            return m.State == ModuleState.Damaged ? $"<color=#ffc94a>{name} 부상</color>" : name;
        }
        if (m.State == ModuleState.Healthy) return null;
        string part = PartKo(m);
        if (crewManager != null && crewManager.IsPlayerRepairInProgress && crewManager.RepairingModule == m)
            return $"<color=#8fe0c8>{part} · 수리 중 {crewManager.PlayerRepairSecondsRemaining:0.0}초</color>";
        return m.State == ModuleState.Destroyed
            ? $"<color=#ff7a6a>{part} 파괴</color>"
            : $"<color=#ffc94a>{part} {Mathf.RoundToInt(m.Hp01 * 100f)}%</color>";
    }

    private static readonly ModuleType[] SwapCrew = { ModuleType.Driver, ModuleType.Gunner, ModuleType.Loader, ModuleType.MachineGunner };

    /// <summary>
    /// 3D에서 이 승무원을 어느 자리에 그릴지 (그 자리 주인의 부품):
    ///  - 다른 자리를 맡았거나 그리로 가고 있는 사람 → 그 자리
    ///  - 자기 자리를 남에게 내준 사람(쓰러졌거나 자리 없이 대기) → 자리 바꿈 사슬을 따라가 마지막에 비어 있는 자리로
    ///    예) 포수 사망, 조종수 → 포수 자리, 무전수 → 조종수 자리: 쓰러진 포수는 비어 있는 무전수 자리에 그림
    ///    (예전엔 "내 자리를 가져간 사람의 원래 자리"까지만 봐서, 교대를 두 번 이어 하면 두 사람이 한 자리에 겹쳐 이름표가 엉켰음)
    ///  - 아무도 내 자리를 안 가져갔으면 → 그대로 (null)
    /// </summary>
    private ModuleDamageController ViewerSeat(ModuleDamageController m)
    {
        if (m == null || crewManager == null || !IsCrewType(m.Type) || m.Type == ModuleType.Commander) return null;
        ModuleType? t = SeatTarget(m.Type);
        if (t.HasValue) return FindModule(t.Value, 0);
        ModuleType cur = m.Type;
        for (int i = 0; i < SwapCrew.Length; i++)
        {
            ModuleType? taker = TakerOf(cur);
            if (!taker.HasValue) return cur == m.Type ? null : FindModule(cur, 0);   // cur 자리가 비어 있음
            cur = taker.Value;
        }
        return null;
    }

    /// <summary>이 승무원이 자기 자리 말고 맡은(또는 가고 있는) 자리. 없으면 null</summary>
    private ModuleType? SeatTarget(ModuleType crew)
    {
        if (crewManager.IsPlayerSwapInProgress && crewManager.MovingCrewType == crew) return crewManager.MovingTargetSeat;
        ModuleType seat = crewManager.GetAssignedSeatForCrew(crew);
        return seat != ModuleType.Commander && seat != crew ? seat : (ModuleType?)null;
    }

    /// <summary>이 자리를 가져간(또는 가고 있는) 다른 승무원</summary>
    private ModuleType? TakerOf(ModuleType seat)
    {
        foreach (ModuleType other in SwapCrew)
            if (other != seat && SeatTarget(other) == seat) return other;
        return null;
    }

    /// <summary>작업 중인 승무원·수리 중인 부품은 깜빡여서 눈에 띄게</summary>
    private Color? ViewerPulse(ModuleDamageController m)
    {
        if (m == null || crewManager == null) return null;
        if (crewManager.IsPlayerRepairInProgress && (crewManager.RepairingModule == m || (IsCrewType(m.Type) && crewManager.RepairingCrewType == m.Type)))
            return new Color(0.45f, 1f, 0.82f, 0.8f);
        if (IsCrewType(m.Type) && crewManager.IsPlayerSuppressionInProgress && crewManager.SuppressingCrewType == m.Type)
            return new Color(1f, 0.45f, 0.2f, 0.85f);
        if (IsCrewType(m.Type) && crewManager.IsPlayerSwapInProgress && crewManager.MovingCrewType == m.Type)
            return new Color(1f, 0.85f, 0.35f, 0.8f);
        return null;
    }

    private string ViewerHint(ModuleDamageController m, bool crew)
    {
        if (m == null || crewManager == null) return null;
        if (crew)
        {
            if (m.State == ModuleState.Destroyed) return null;
            bool heal = crewManager.CanUseMedkit(m.Type);
            if (m.Type == ModuleType.Commander) return heal ? "클릭: 구급상자로 치료" : null;
            bool fire = moduleManager != null && moduleManager.IsOnFire && crewManager.CanAssignFireSuppression(m.Type);
            return "클릭: " + (heal ? "치료 · " : "") + (fire ? "화재 진압 · " : "") + "자리 교대";
        }
        return m.State != ModuleState.Healthy ? "클릭: 수리할 승무원 지정" : null;
    }

    /// <summary>
    /// 목록의 줄 옆에 지시 메뉴를 띄움. openRight = 줄의 오른쪽에 펼침(왼쪽 목록용), 아니면 줄의 왼쪽에(오른쪽 목록용).
    /// (씬에 저장된 팝업 기준점 값은 예전 세 칸 배치용이라 쓰지 않음 — 그 값 때문에 메뉴가 화면 밖으로 나갔음)
    /// </summary>
    private void ShowPopupAt(GameObject panel, RectTransform rect, RectTransform anchor, List<(string label, UnityEngine.Events.UnityAction action)> options, bool openRight)
    {
        if (panel == null) return;

        // 기존 버튼 제거
        for (int i = panel.transform.childCount - 1; i >= 0; i--)
            DestroyImmediate(panel.transform.GetChild(i).gameObject);

        // 새 버튼 추가
        foreach (var (label, action) in options)
            AddPopupButton(panel, label, action);

        // 줄의 위쪽 모서리 기준: [1] = 왼쪽 위, [2] = 오른쪽 위
        Vector3[] corners = new Vector3[4];
        anchor.GetWorldCorners(corners);
        Vector2 corner = mainPanelRect.InverseTransformPoint(openRight ? corners[2] : corners[1]);

        rect.pivot = openRight ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
        Vector2 pos = corner + panelSize * 0.5f + new Vector2(openRight ? 8f : -8f, 0f);
        // 창 밖으로 나가지 않게
        float w = rect.sizeDelta.x, h = 12f + options.Count * 34f;
        pos.x = openRight ? Mathf.Min(pos.x, panelSize.x - w - 8f) : Mathf.Max(pos.x, w + 8f);
        pos.y = Mathf.Clamp(pos.y, h + 8f, panelSize.y - 8f);
        rect.anchoredPosition = pos;
        panel.SetActive(true);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
    }

    private void AddPopupButton(GameObject panel, string label, UnityEngine.Events.UnityAction action)
    {
        GameObject go = new GameObject(label,
            typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(panel.transform, false);

        Image img = go.GetComponent<Image>();
        img.color = new Color(1f, 1f, 1f, 0.04f);

        Button btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = btn.colors;
        cb.normalColor      = new Color(1f, 1f, 1f, 0.04f);
        cb.highlightedColor = new Color(1f, 1f, 1f, 0.14f);
        cb.pressedColor     = new Color(1f, 1f, 1f, 0.22f);
        cb.selectedColor    = new Color(1f, 1f, 1f, 0.10f);
        btn.colors = cb;
        btn.onClick.AddListener(action);

        go.GetComponent<LayoutElement>().preferredHeight = 30f;

        Text text = CreateText(label + "Text", go.transform, label, 16, TextAnchor.MiddleLeft, titleColor);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(10f, 0f);
        text.rectTransform.offsetMax = new Vector2(-6f, 0f);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow   = VerticalWrapMode.Truncate;
    }

    private void HideCrewPopup()
    {
        if (crewPopupPanel != null) crewPopupPanel.SetActive(false);
        popupCrewType = ModuleType.Commander;
    }

    private void HideModulePopup()
    {
        if (modulePopupPanel != null) modulePopupPanel.SetActive(false);
        popupModule = null;
    }

    private void HideAllPopups()
    {
        HideCrewPopup();
        HideModulePopup();
    }

    // ── Refresh ──────────────────────────────────────────────────

    private void RefreshUI()
    {
        if (moduleManager == null) moduleManager = GetComponent<ModuleManager>();
        if (moduleManager == null) return;

        CacheModules();
        RefreshCrewRows();
        RefreshModuleRows();
        RefreshActionPanel();
    }

    private void RefreshCrewRows()
    {
        for (int i = 0; i < crewRows.Count; i++)
        {
            CrewRow row = crewRows[i];
            ModuleDamageController module = FindModule(row.type, row.indexWithinType);

            if (module == null)
            {
                // 모듈 미설정 크루는 살아있는 것으로 간주
                if (row.type == ModuleType.Commander)
                {
                    row.valueText.text  = "플레이어";
                    row.valueText.color = normalColor;
                    if (row.button != null) row.button.interactable = false;
                }
                else
                {
                    row.valueText.text  = crewManager != null ? crewManager.GetCrewSeatLabel(row.type) : "정상";
                    row.valueText.color = normalColor;
                    if (row.button != null) row.button.interactable = true;
                }
                if (row.labelText != null) row.labelText.color = (popupCrewType == row.type) ? normalColor : titleColor;
                continue;
            }

            if (crewManager != null && crewManager.IsPlayerRepairInProgress && crewManager.RepairingCrewType == row.type)
            {
                string moduleName = crewManager.RepairingModule != null ? PartKo(crewManager.RepairingModule) : "부품";
                row.valueText.text  = $"수리 중: {moduleName}";
                row.valueText.color = damagedColor;
                if (row.button != null) row.button.interactable = false;
            }
            else if (crewManager != null && crewManager.IsPlayerSuppressionInProgress && crewManager.SuppressingCrewType == row.type)
            {
                row.valueText.text  = "소화 중";
                row.valueText.color = fireColor;
                if (row.button != null) row.button.interactable = false;
            }
            else if (crewManager != null && crewManager.IsPlayerSwapInProgress && crewManager.MovingCrewType == row.type)
            {
                row.valueText.text  = crewManager.GetCrewSeatLabel(row.type);
                row.valueText.color = damagedColor;
                if (row.button != null) row.button.interactable = false;
            }
            else if (module.State == ModuleState.Destroyed)
            {
                row.valueText.text  = "사망";
                row.valueText.color = destroyedColor;
                if (row.button != null) row.button.interactable = false;
            }
            else if (module.State == ModuleState.Damaged)
            {
                row.valueText.text  = crewManager != null ? crewManager.GetCrewSeatLabel(row.type) : $"{Mathf.RoundToInt(module.Hp01 * 100f)}%";
                row.valueText.color = damagedColor;
                if (row.button != null) row.button.interactable = row.type != ModuleType.Commander;
            }
            else
            {
                string seatLabel = crewManager != null ? crewManager.GetCrewSeatLabel(row.type) : "정상";
                bool isReassigned = crewManager != null
                    && crewManager.GetAssignedSeatForCrew(row.type) != row.type
                    && crewManager.GetAssignedSeatForCrew(row.type) != ModuleType.Commander;
                row.valueText.text  = seatLabel;
                row.valueText.color = isReassigned ? damagedColor : normalColor;
                if (row.button != null) row.button.interactable = row.type != ModuleType.Commander;
            }

            if (row.labelText != null)
                row.labelText.color = (popupCrewType == row.type) ? normalColor : titleColor;
        }
    }

    private void RefreshModuleRows()
    {
        List<ModuleDamageController> damaged   = new List<ModuleDamageController>();
        List<ModuleDamageController> destroyed = new List<ModuleDamageController>();

        for (int i = 0; i < cachedModules.Length; i++)
        {
            ModuleDamageController module = cachedModules[i];
            if (module == null || IsCrewType(module.Type)) continue;

            if (module.State == ModuleState.Destroyed) destroyed.Add(module);
            else if (module.State == ModuleState.Damaged) damaged.Add(module);
        }

        ApplyModuleList(damagedRows,   damaged,   damagedColor,   "없음");
        ApplyModuleList(destroyedRows, destroyed, destroyedColor, "없음");
    }

    private void ApplyModuleList(List<ModuleRowUI> rows, List<ModuleDamageController> values, Color activeColor, string emptyText)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            ModuleRowUI row = rows[i];
            if (i < values.Count)
            {
                ModuleDamageController module = values[i];
                row.module        = module;
                bool isBeingRepaired = crewManager != null
                    && crewManager.IsPlayerRepairInProgress
                    && crewManager.RepairingModule == module;
                string repairSuffix = isBeingRepaired
                    ? $" ← {GetCurrentRoleLabel(crewManager.RepairingCrewType)} ({crewManager.PlayerRepairSecondsRemaining:0.0}초)"
                    : string.Empty;
                row.text.text     = BuildModuleRowLabel(module) + repairSuffix;
                row.text.color    = isBeingRepaired ? normalColor : activeColor;
                row.background.color = (popupModule == module)
                    ? new Color(1f, 1f, 1f, 0.10f)
                    : new Color(1f, 1f, 1f, 0.015f);
                if (!row.root.activeSelf) row.root.SetActive(true);
            }
            else if (i == 0 && values.Count == 0)
            {
                row.module        = null;
                row.text.text     = emptyText;
                row.text.color    = emptyColor;
                row.background.color = new Color(1f, 1f, 1f, 0.015f);
                if (!row.root.activeSelf) row.root.SetActive(true);
            }
            else
            {
                row.module        = null;
                row.text.text     = string.Empty;
                row.background.color = new Color(1f, 1f, 1f, 0.015f);
                if (row.root.activeSelf) row.root.SetActive(false);   // 빈 줄은 숨김
            }
        }
    }

    private void RefreshActionPanel()
    {
        if (selectionText == null) return;
        if (crewManager == null) crewManager = GetComponent<PlayerCrewManager>();

        // 화재 진압 — 최우선
        bool fireActive = moduleManager != null && moduleManager.IsOnFire;
        if (fireActive)
        {
            int remaining = crewManager != null
                ? crewManager.MaxSuppression - crewManager.SuppressionCount
                : 0;

            actionTitleText.text  = "화재 진압";
            actionTitleText.color = fireColor;

            if (crewManager != null && crewManager.IsPlayerSuppressionInProgress)
                selectionText.text = $"{GetSeatDisplayName(crewManager.SuppressingCrewType)} 소화 중… ({crewManager.PlayerSuppressionSecondsRemaining:0.0}초)  [남은 소화기 {remaining}/{crewManager.MaxSuppression}]";
            else
                selectionText.text = $"불을 끌 승무원을 지정하세요 (아래 버튼 또는 3D 화면의 승무원 클릭).  [남은 소화기 {remaining}/{(crewManager != null ? crewManager.MaxSuppression : 3)}]";

            suppressionButtonsRow?.SetActive(true);
            SetButtonState(suppressDriverButton, crewManager != null && crewManager.CanAssignFireSuppression(ModuleType.Driver));
            SetButtonState(suppressGunnerButton, crewManager != null && crewManager.CanAssignFireSuppression(ModuleType.Gunner));
            SetButtonState(suppressLoaderButton, crewManager != null && crewManager.CanAssignFireSuppression(ModuleType.Loader));
            SetButtonState(suppressMGButton,     crewManager != null && crewManager.CanAssignFireSuppression(ModuleType.MachineGunner));
            return;
        }

        // 기본 상태
        suppressionButtonsRow?.SetActive(false);
        actionTitleText.text  = "상태";
        actionTitleText.color = titleColor;

        int suppressLeft = crewManager != null ? crewManager.MaxSuppression - crewManager.SuppressionCount : 3;
        int maxSuppress  = crewManager != null ? crewManager.MaxSuppression : 3;
        int medLeft = crewManager != null ? crewManager.MedkitsLeft : 3;
        int medMax  = crewManager != null ? crewManager.MaxMedkits : 3;
        selectionText.text = $"3D 화면이나 목록에서 승무원을 클릭하면 치료·자리 교대, 손상된 부품을 클릭하면 수리합니다.  [소화기 {suppressLeft}/{maxSuppress} · 구급상자 {medLeft}/{medMax}]";
    }

    // ── Actions ──────────────────────────────────────────────────

    private void TryAssignFireSuppression(ModuleType crewType)
    {
        if (crewManager == null) crewManager = GetComponent<PlayerCrewManager>();
        crewManager?.StartFireSuppression(crewType);
    }

    // ── Button Factories ─────────────────────────────────────────

    private Button CreateActionButton(Transform parent, string label)
    {
        GameObject go = new GameObject(label,
            typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);

        go.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.08f);

        Button button = go.GetComponent<Button>();
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = button.colors;
        cb.normalColor      = new Color(1f, 1f, 1f, 0.08f);
        cb.highlightedColor = new Color(1f, 1f, 1f, 0.16f);
        cb.pressedColor     = new Color(1f, 1f, 1f, 0.24f);
        cb.selectedColor    = new Color(1f, 1f, 1f, 0.16f);
        cb.disabledColor    = new Color(1f, 1f, 1f, 0.03f);
        button.colors = cb;

        LayoutElement layout = go.GetComponent<LayoutElement>();
        layout.preferredWidth  = 200f;
        layout.preferredHeight = 34f;

        Text text = CreateText("Label", go.transform, label, 16, TextAnchor.MiddleLeft, titleColor);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(14f, 0f);
        text.rectTransform.offsetMax = new Vector2(-10f, 0f);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 12;
        text.resizeTextMaxSize = 16;

        return button;
    }

    private Button CreateSuppressionButton(Transform parent, string crewLabel, ModuleType crewType)
    {
        Button button = CreateActionButton(parent, crewLabel);
        button.onClick.AddListener(() => TryAssignFireSuppression(crewType));
        return button;
    }

    private void SetButtonState(Button button, bool enabled)
    {
        if (button == null) return;
        button.interactable = enabled;
    }

    // ── Helpers ──────────────────────────────────────────────────

    private static string BuildModuleRowLabel(ModuleDamageController module)
    {
        if (module == null) return string.Empty;

        string label = PartKo(module);

        return module.State == ModuleState.Damaged
            ? $"- {label} ({Mathf.RoundToInt(module.Hp01 * 100f)}%)"
            : "- " + label;
    }

    private ModuleDamageController FindModule(ModuleType type, int indexWithinType)
    {
        if (cachedModules == null) return null;

        int found = 0;
        for (int i = 0; i < cachedModules.Length; i++)
        {
            ModuleDamageController module = cachedModules[i];
            if (module == null || module.Type != type) continue;
            if (found == indexWithinType) return module;
            found++;
        }

        return null;
    }

    private void CacheModules()
    {
        if (moduleManager == null) moduleManager = GetComponent<ModuleManager>();
        // 켜진 부품만 (전차 안에 꺼진 옛 "Interior" 사본이 있어 포함하면 승무원 상태를 사본에서 읽게 됨)
        cachedModules = moduleManager != null
            ? moduleManager.GetComponentsInChildren<ModuleDamageController>(false)
            : GetComponentsInChildren<ModuleDamageController>(false);
    }

    private static bool IsCrewType(ModuleType type)
    {
        return type == ModuleType.Commander
            || type == ModuleType.Gunner
            || type == ModuleType.Loader
            || type == ModuleType.Driver
            || type == ModuleType.MachineGunner;
    }

    private string GetCurrentRoleLabel(ModuleType crewType)
    {
        if (crewManager == null) return GetSeatDisplayName(crewType);
        ModuleType seat = crewManager.GetAssignedSeatForCrew(crewType);
        return (seat != ModuleType.Commander) ? GetSeatDisplayName(seat) : GetSeatDisplayName(crewType);
    }

    private static string GetSeatDisplayName(ModuleType seatType)
    {
        switch (seatType)
        {
            case ModuleType.Commander:     return "전차장";
            case ModuleType.Driver:        return "조종수";
            case ModuleType.Gunner:        return "포수";
            case ModuleType.Loader:        return "장전수";
            case ModuleType.MachineGunner: return "무전수";
            default:                       return seatType.ToString();
        }
    }

    /// <summary>부품 이름(프리팹의 영어 partName)을 한글로</summary>
    private static string PartKo(ModuleDamageController m)
    {
        if (m == null) return "";
        string n = string.IsNullOrWhiteSpace(m.PartName) ? m.Type.ToString() : m.PartName;
        string side = n.Contains("Left") ? "좌측 " : n.Contains("Right") ? "우측 " : "";
        if (n.Contains("Turret Ammo")) return "포탑 탄약고";
        if (n.Contains("Breech"))      return "포 폐쇄기";
        if (n.Contains("Track"))       return side + "궤도";
        if (n.Contains("Fuel"))        return side + "연료탱크";
        if (n.Contains("Machine Gunner")) return "무전수";
        if (n == MachineGunModules.CoaxName) return "동축 기관총";
        if (n == MachineGunModules.HullName) return "차체 기관총";
        if (n == MachineGunModules.RearName) return "포탑 후방 기관총";
        if (n.Contains("Gunner"))      return "포수";
        if (n.Contains("Ammo"))        return "탄약고";
        if (n.Contains("Engine"))      return "엔진";
        if (n.Contains("Transmission")) return "변속기";
        if (n.Contains("Gun"))         return "주포";
        if (n.Contains("Commander"))   return "전차장";
        if (n.Contains("Driver"))      return "조종수";
        if (n.Contains("Loader"))      return "장전수";
        return n;
    }

    /// <summary>
    /// 창이 열려 있으면 게임을 아주 느리게, 닫으면 원래 속도로 부드럽게 (실제 시간 기준).
    /// 일시정지 메뉴(timeScale 0)나 컷씬이 시간을 쥐고 있을 때는 건드리지 않음.
    /// </summary>
    private void UpdateSlowMo()
    {
        // 컷씬이 시작되면 창을 닫고 시간 조절을 컷씬에 넘김
        if (BossCutscene.Active || IntroCutscene.Active)
        {
            if (overlayRoot != null && overlayRoot.activeSelf) Toggle();
            if (slowMoOwned) { if (baseFixedDelta > 0f) Time.fixedDeltaTime = baseFixedDelta; slowMoOwned = false; }
            return;
        }
        if (PauseMenuUI.IsOpen || Time.timeScale <= 0f) return;
        bool open = overlayRoot != null && overlayRoot.activeSelf;
        if (!open && !slowMoOwned) return;

        if (baseFixedDelta < 0f) baseFixedDelta = Time.fixedDeltaTime;
        float target = open ? slowMoScale : 1f;
        float step = (1f - slowMoScale) * Time.unscaledDeltaTime / Mathf.Max(0.01f, slowMoRamp);
        Time.timeScale = Mathf.MoveTowards(Time.timeScale, target, step);
        Time.fixedDeltaTime = baseFixedDelta * Time.timeScale;
        slowMoOwned = open || Time.timeScale < 0.999f;
        if (!slowMoOwned) { Time.timeScale = 1f; Time.fixedDeltaTime = baseFixedDelta; }
    }

    private void Toggle()
    {
        if (overlayRoot == null)
            BuildUI();

        bool next = !overlayRoot.activeSelf;
        overlayRoot.SetActive(next);
        IsInputCaptured = next;

        if (!next) { HideAllPopups(); if (xrayViewer != null) xrayViewer.Close(); }
        else
        {
            if (xrayViewer != null) xrayViewer.Open();
            RefreshUI();
            if (crewManager != null) crewManager.FlushCrewReports();   // 차내를 점검할 때 "포수 사망!" 등 보고
        }
    }

    private RectTransform CreateImageRect(string name, Transform parent, Vector2 anchor, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot     = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    private void AddOutline(GameObject go, Color color, float thickness)
    {
        Outline outline = go.AddComponent<Outline>();
        outline.effectColor    = color;
        outline.effectDistance = new Vector2(thickness, -thickness);
    }

    private Text CreateText(string name, Transform parent, string content, int fontSize, TextAnchor alignment, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);

        Text text = go.GetComponent<Text>();
        text.font      = builtinFont != null ? builtinFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text      = content;
        text.fontSize  = fontSize;
        text.alignment = alignment;
        text.color     = color;
        text.raycastTarget = false;
        return text;
    }

    private void DestroyOverlayRoot()
    {
        if (overlayRoot == null) return;

        if (Application.isPlaying) Destroy(overlayRoot);
        else DestroyImmediate(overlayRoot);

        overlayRoot = null;
        IsInputCaptured = false;
    }

    /// <summary>
    /// 화면(캔버스 단위)을 거의 다 채우는 창 크기.
    /// 캔버스가 1920x1080 기준으로 늘었다 줄었다 하므로 화면 픽셀이 아니라 캔버스 단위로 계산한다.
    /// </summary>
    private Vector2 GetResponsivePanelSize()
    {
        // CanvasScaler(ScaleWithScreenSize, 1920x1080, match 0.5)와 같은 배율
        float lw = Mathf.Log(Mathf.Max(1, Screen.width) / 1920f, 2f);
        float lh = Mathf.Log(Mathf.Max(1, Screen.height) / 1080f, 2f);
        float scale = Mathf.Pow(2f, Mathf.Lerp(lw, lh, 0.5f));
        float canvasW = Screen.width / scale, canvasH = Screen.height / scale;

        // 3D 뷰가 창 전체를 채우므로 창도 화면을 거의 다 씀 (가장자리로 느려진 게임 화면이 살짝 보임)
        float w = Mathf.Max(minPanelSize.x, canvasW * 0.97f), h = Mathf.Max(minPanelSize.y, canvasH * 0.95f);
        return new Vector2(Mathf.Min(w, canvasW), Mathf.Min(h, canvasH));
    }
}

public sealed class ModuleRowClickHandler : MonoBehaviour, IPointerClickHandler
{
    public Action<PointerEventData.InputButton> OnClicked;

    public void OnPointerClick(PointerEventData eventData)
    {
        OnClicked?.Invoke(eventData.button);
    }
}
