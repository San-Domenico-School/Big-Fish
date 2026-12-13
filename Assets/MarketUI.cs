using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using BigFish;

/// <summary>
/// The fish market counter: a live price board on the left and "your hold" sell panel on the right.
/// Built entirely in code with UIKit, so just drop this on any GameObject in the scene.
///
/// UI ONLY. Whoever owns the dock trigger just calls Open() / Close() / Toggle().
/// Prices come from Zo_MarketSystem if one is in the scene; otherwise from SufianS_EconomyManager.
/// The hold comes from PlayerManager. Sales always go through PlayerManager (directly when using
/// Zo's market, or via EconomyManager.RequestTrade), so this never changes money or inventory itself.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("UI/Market UI")]
public class MarketUI : MonoBehaviour
{
    [Header("References (auto-found if left empty)")]
    [Tooltip("Zo's market. If there is one in the scene, prices and selling use it instead of the SufianS economy.")]
    [SerializeField] Zo_MarketSystem zoMarket;
    [SerializeField] SufianS_EconomyManager economy;
    [SerializeField] PlayerManager player;

    [Header("Zo Market")]
    [Tooltip("How often (seconds) the open market re-reads Zo_MarketSystem's prices.")]
    [Min(0.1f)] [SerializeField] float zoRefreshInterval = 0.5f;

    [Header("Look")]
    [SerializeField] string shopName = "Fish Market";
    [SerializeField] string shopBlurb = "Prices move with what's left in the water.";
    [SerializeField] int canvasSortOrder = 50;

    [Header("Opening")]
    [Tooltip("Key that opens/closes the market. Only works while the boat is inside a MarketZone trigger.")]
    [SerializeField] Key toggleKey = Key.M;
    [Tooltip("Stop the boat while the market is open.")]
    [SerializeField] bool anchorBoatWhileOpen = true;

    [Header("History")]
    [Tooltip("How many market updates the little price chart remembers.")]
    [Min(2)] [SerializeField] int historyLength = 12;

    public bool IsOpen => _group != null && _group.alpha > 0.01f;
    public event Action Opened;
    public event Action Closed;
    /// <summary>True while the boat is inside at least one MarketZone, or always if the scene has no MarketZone.</summary>
    public bool canOpenMarket => _zonesInside > 0 || _noZonesInScene;

    int _zonesInside;
    bool _noZonesInScene;
    BigFish.BoatController _dockedBoat;
    GameObject _promptRoot;

    // ---- built UI ----
    Canvas _canvas;
    CanvasGroup _group;
    RectTransform _priceList;
    Text _moneyText, _subHeader, _breakdown, _quote, _quoteSub, _status;
    Button _sellAllBtn;
    RectTransform _holdList;
    float _statusTimer;

    // ---- data ----
    readonly Dictionary<string, List<float>> _history = new Dictionary<string, List<float>>();
    readonly Dictionary<string, Row> _rows = new Dictionary<string, Row>();
    SpeciesQuote[] _quotes = Array.Empty<SpeciesQuote>();
    bool _dirty = true;
    CursorLockMode _prevLock;
    bool _prevCursorVisible;
    float _zoRefreshTimer;

    /// <summary>True when prices and selling come from Zo_MarketSystem.</summary>
    bool UsingZoMarket => zoMarket != null;

    /// <summary>True if there is something that can actually buy fish.</summary>
    bool CanSell => UsingZoMarket ? player != null : economy != null;

    class Row
    {
        public Text Price, Sell, Trend, Held;
        public Sparkline Spark;
        public Image Demand;
    }

    // ================================================================ lifecycle

    void Awake()
    {
        if (zoMarket == null) zoMarket = FindAnyObjectByType<Zo_MarketSystem>();
        if (economy == null) economy = FindAnyObjectByType<SufianS_EconomyManager>();
        if (player == null) player = FindAnyObjectByType<PlayerManager>();

        // The market can't work without something setting prices and something holding the
        // player's money and fish. If the scene is missing them, make default ones.
        if (zoMarket == null && economy == null)
        {
            zoMarket = new GameObject("Zo Market System (auto)").AddComponent<Zo_MarketSystem>();
            Debug.Log("MarketUI: no market in the scene, so it added a Zo_MarketSystem. " +
                      "Add one to the scene yourself to keep it and change its settings.", zoMarket);
        }
        if (player == null)
        {
            player = new GameObject("Player Manager (auto)").AddComponent<PlayerManager>();
            Debug.Log("MarketUI: no PlayerManager in the scene, so it added one (starts with $0 and 20 hold slots). " +
                      "Add one to the scene yourself to keep it and change its settings.", player);
        }

        // Scenes without a dock trigger (e.g. UI test scenes) can open the market from anywhere.
        _noZonesInScene = FindAnyObjectByType<MarketZone>(FindObjectsInactive.Include) == null;
        EnsureEventSystem();
        Build();
        SetVisible(false);
    }

    void OnEnable()
    {
        // When Zo's market is in charge, ignore the SufianS economy's price updates.
        if (economy != null && !UsingZoMarket)
        {
            economy.MarketUpdated += PresentMarket;
            economy.SpeciesPriceUpdated += PresentSpecies;
            economy.TradeFinished += OnTradeFinished;
        }
        if (player != null) player.PlayerDataChanged += OnPlayerData;
    }

    void OnDisable()
    {
        if (economy != null)
        {
            economy.MarketUpdated -= PresentMarket;
            economy.SpeciesPriceUpdated -= PresentSpecies;
            economy.TradeFinished -= OnTradeFinished;
        }
        if (player != null) player.PlayerDataChanged -= OnPlayerData;
    }

    void Start()
    {
        ReloadPrices();
    }

    /// <summary>Re-reads every price from whichever market is in use.</summary>
    void ReloadPrices()
    {
        if (UsingZoMarket) PresentMarket(BuildZoReport());
        else if (economy != null) PresentMarket(economy.GetMarketReport());
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (canOpenMarket && toggleKey != Key.None && kb[toggleKey].wasPressedThisFrame) Toggle();
            if (IsOpen && kb.escapeKey.wasPressedThisFrame) Close();
            if (IsOpen && kb.spaceKey.wasPressedThisFrame) SellEverything();
        }

        if (_statusTimer > 0f)
        {
            _statusTimer -= Time.unscaledDeltaTime;
            if (_statusTimer <= 0f) _status.text = "";
        }

        // Zo's prices change every frame with no events, so re-read them while the market is open.
        if (IsOpen && UsingZoMarket)
        {
            _zoRefreshTimer -= Time.unscaledDeltaTime;
            if (_zoRefreshTimer <= 0f)
            {
                _zoRefreshTimer = zoRefreshInterval;
                ReloadPrices();
            }
        }

        bool showPrompt = _zonesInside > 0 && !IsOpen;
        if (_promptRoot != null && _promptRoot.activeSelf != showPrompt) _promptRoot.SetActive(showPrompt);
        if (IsOpen && _dirty) Refresh();
    }

    // ================================================================ market zones (called by MarketZone)

    public void EnterZone(BigFish.BoatController boat)
    {
        _zonesInside++;
        if (boat != null) _dockedBoat = boat;
    }

    public void ExitZone(BigFish.BoatController boat)
    {
        _zonesInside = Mathf.Max(0, _zonesInside - 1);
        if (_zonesInside == 0)
        {
            Close();
            _dockedBoat = null;
        }
    }

    // ================================================================ public API (for the trigger)

    public void Open()
    {
        if (IsOpen) return;
        ReloadPrices();
        _zoRefreshTimer = zoRefreshInterval;
        _prevLock = Cursor.lockState;
        _prevCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        SetVisible(true);
        if (anchorBoatWhileOpen && _dockedBoat != null) _dockedBoat.Anchored = true;
        _dirty = true;
        Refresh();
        Opened?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen) return;
        SetVisible(false);
        if (anchorBoatWhileOpen && _dockedBoat != null) _dockedBoat.Anchored = false;
        Cursor.lockState = _prevLock;
        Cursor.visible = _prevCursorVisible;
        Closed?.Invoke();
    }

    public void Toggle() { if (IsOpen) Close(); else Open(); }

    // ================================================================ IEconomyUi
    // (also subscribed to the economy's events, so dragging this into its "Ui Manager" slot is optional)

    public void PresentMarket(MarketReport report)
    {
        _quotes = report.Species ?? Array.Empty<SpeciesQuote>();
        // Zo's market keeps its own week of history (filled in by BuildZoReport).
        if (!UsingZoMarket)
            foreach (var q in _quotes) PushHistory(q);
        if (_priceList != null && _rows.Count != _quotes.Length) BuildPriceRows();
        _dirty = true;
    }

    public void PresentSpecies(SpeciesQuote quote)
    {
        for (int i = 0; i < _quotes.Length; i++)
            if (_quotes[i].Id == quote.Id) { _quotes[i] = quote; break; }
        PushHistory(quote);
        _dirty = true;
    }

    public void OnTradeFinished(EconomyTradeResult result)
    {
        if (!result.Result.Succeeded && result.Result.Status != TransactionStatus.Deferred)
            ShowStatus(string.IsNullOrEmpty(result.Result.Reason) ? "Sale failed." : result.Result.Reason, UIKit.Bad);
        _dirty = true;
    }

    void OnPlayerData(PlayerDataSnapshot _) => _dirty = true;

    // ================================================================ selling

    void SellSpecies(string id, int count)
    {
        if (!CanSell || count <= 0) return;
        if (TrySell(id, count, out int earned))
            ShowStatus($"Sold {count}x {NameOf(id)} for {UIKit.Money(earned)}", UIKit.Good);
        _dirty = true;
    }

    void SellEverything()
    {
        if (!CanSell || player == null) return;
        var fish = player.GetPlayerData().Fish ?? Array.Empty<ItemRecord>();
        int total = 0, sold = 0;
        foreach (var f in fish)
        {
            if (f.Count <= 0 || !IsOnMarket(f.Id)) continue;
            if (TrySell(f.Id, f.Count, out int earned)) { total += earned; sold += f.Count; }
        }
        if (sold > 0) ShowStatus($"Sold {sold} fish for {UIKit.Money(total)}", UIKit.Good);
        else ShowStatus("Nothing in the hold to sell.", UIKit.Warn);
        _dirty = true;
    }

    /// <summary>Sells fish through whichever market is in use. Returns true if the sale went through.</summary>
    bool TrySell(string id, int count, out int earned)
    {
        earned = 0;

        if (!UsingZoMarket)
        {
            var r = economy.RequestTrade(new TradeOrder
            {
                Kind = TransactionKind.Sale,
                Category = PlayerItemCategory.Fish,
                ItemId = id,
                Quantity = count
            });
            if (!r.Result.Succeeded) return false;
            earned = r.TotalValue;
            return true;
        }

        // ---- Zo market ----
        // 1) Ask Zo's market what these fish are worth (this includes the price drop from selling a lot).
        if (!TryGetZoSpecies(id, out Species species)) return false;
        List<CaughtFish> batch = MakeBatch(species, count);
        int value = zoMarket.Quote(batch);

        // 2) Have the PlayerManager take the fish out of the hold and add the money.
        var result = player.CompleteTransaction(new TransactionRequest
        {
            TransactionId = Guid.NewGuid().ToString("N"),
            Kind = TransactionKind.Sale,
            Category = PlayerItemCategory.Fish,
            ItemId = id,
            DisplayName = NameOf(id),
            Quantity = count,
            TotalValue = value,
            SlotCostPerUnit = 1
        });

        bool accepted = result.Succeeded || result.Status == TransactionStatus.Deferred;
        if (!accepted)
        {
            ShowStatus(string.IsNullOrEmpty(result.Reason) ? "Sale failed." : result.Reason, UIKit.Bad);
            return false;
        }

        // 3) Tell Zo's market the fish were sold, so prices react.
        zoMarket.Sell(batch);
        earned = value;
        ReloadPrices();
        return true;
    }

    // ================================================================ Zo market

    /// <summary>Turns Zo_MarketSystem's prices into the price-board format this UI uses.</summary>
    MarketReport BuildZoReport()
    {
        var quotes = new SpeciesQuote[SpeciesDef.Count];

        for (int i = 0; i < SpeciesDef.Count; i++)
        {
            SpeciesDef def = SpeciesDef.All[i];
            Species species = def.Species;
            int price = zoMarket.ListedPrice(species);

            quotes[i] = new SpeciesQuote
            {
                Id = def.Id,
                DisplayName = def.Name,
                BasePrice = def.BasePrice,
                // Demand can swing from 0.55x to 1.75x the base price.
                MinPrice = Mathf.Max(1, Mathf.RoundToInt(def.BasePrice * 0.55f)),
                MaxPrice = Mathf.RoundToInt(def.BasePrice * 1.75f),
                // The demand bar shows demand after any glut from the player's own selling.
                Demand = zoMarket.Demand(species) * zoMarket.SupplyFactor(species),
                Supply = 1f,
                Price = price,
                SellPrice = price,   // Zo's market pays the listed price
            };

            // Chart = the last week of daily prices, plus the price right now.
            var history = new List<float>(zoMarket.History(species)) { price };
            _history[def.Id] = history;
        }

        return new MarketReport { Species = quotes };
    }

    /// <summary>Finds Zo's Species for a fish id like "bluefin_tuna".</summary>
    static bool TryGetZoSpecies(string id, out Species species)
    {
        foreach (SpeciesDef def in SpeciesDef.All)
        {
            if (def.Id == id)
            {
                species = def.Species;
                return true;
            }
        }
        species = default;
        return false;
    }

    /// <summary>
    /// A batch of fish for Zo's market. The hold doesn't record fish size yet,
    /// so every fish is treated as fully grown.
    /// </summary>
    static List<CaughtFish> MakeBatch(Species species, int count)
    {
        var batch = new List<CaughtFish>(count);
        for (int i = 0; i < count; i++)
            batch.Add(new CaughtFish { Species = species, Maturity = 1f });
        return batch;
    }

    /// <summary>What a stack of fish in the hold would sell for right now.</summary>
    int HoldValue(string id, int count, SpeciesQuote quote)
    {
        if (UsingZoMarket && TryGetZoSpecies(id, out Species species))
            return zoMarket.Quote(MakeBatch(species, count));
        return quote.SellPrice * count;
    }

    // ================================================================ build

    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        es.transform.SetParent(null);
    }

    void Build()
    {
        _canvas = UIKit.CreateCanvas("MarketUI_Canvas", canvasSortOrder);
        _canvas.transform.SetParent(transform, false);

        var root = UIKit.Box(_canvas.transform, "MarketRoot", UIKit.Dim);
        UIKit.Stretch(root.rectTransform);
        _group = root.gameObject.AddComponent<CanvasGroup>();

        // "press M" hint shown while the boat is in a market zone (lives outside the hidden panel)
        var promptBg = UIKit.Round(UIKit.Box(_canvas.transform, "OpenPrompt", UIKit.Panel), 10f);
        UIKit.Place(promptBg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(340f, 44f));
        promptBg.raycastTarget = false;
        var prompt = UIKit.Label(promptBg.transform, "Text", $"Press [{toggleKey}] to open the {shopName}", 16,
                                 UIKit.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
        UIKit.Stretch(prompt.rectTransform);
        prompt.raycastTarget = false;
        _promptRoot = promptBg.gameObject;
        _promptRoot.SetActive(false);

        var frame = UIKit.PanelBox(root.transform, "Frame", new Color(0.135f, 0.085f, 0.055f, 0.96f), UIKit.Gold);
        UIKit.Place(frame, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180f, 690f));

        var header = UIKit.Label(frame, "Header", shopName.ToUpper(), 26, UIKit.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
        UIKit.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(28f, -18f), new Vector2(640f, 32f));

        _subHeader = UIKit.Label(frame, "Sub", "", 14, UIKit.Muted);
        UIKit.Place(_subHeader.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -52f), new Vector2(760f, 20f));

        _moneyText = UIKit.Label(frame, "Money", "$0", 28, UIKit.Gold, TextAnchor.UpperRight, FontStyle.Bold);
        UIKit.Place(_moneyText.rectTransform, new Vector2(1f, 1f), new Vector2(-26f, -18f), new Vector2(380f, 34f));

        var close = UIKit.Btn(frame, "Close", "LEAVE  [ESC]", Close, UIKit.BtnStop, 13);
        UIKit.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-26f, -54f), new Vector2(160f, 28f));

        var content = UIKit.Rect(frame, "Content");
        UIKit.Place(content, new Vector2(0f, 1f), new Vector2(26f, -96f), new Vector2(1128f, 574f));

        // ---- left: price board ----
        var head = UIKit.Rect(content, "ColumnHeads");
        UIKit.Anchor(head, new Vector2(0f, 1f), new Vector2(0.66f, 1f), new Vector2(0f, -24f), Vector2.zero);
        HeadLabel(head, "SPECIES", new Vector2(0f, 1f), new Vector2(14f, -4f), 120f, TextAnchor.UpperLeft);
        HeadLabel(head, "BUY / SELL", new Vector2(1f, 1f), new Vector2(-230f, -4f), 130f, TextAnchor.UpperRight);
        HeadLabel(head, "RECENT", new Vector2(1f, 1f), new Vector2(-104f, -4f), 100f, TextAnchor.UpperRight);
        HeadLabel(head, "DEMAND", new Vector2(1f, 1f), new Vector2(-14f, -4f), 80f, TextAnchor.UpperRight);

        _priceList = UIKit.ScrollColumn(content, "PriceList", 6f);
        UIKit.Anchor((RectTransform)_priceList.parent, Vector2.zero, new Vector2(0.66f, 1f), Vector2.zero, new Vector2(0f, -28f));

        // ---- right: your hold ----
        var right = UIKit.PanelBox(content, "SellPanel", UIKit.PanelLo, UIKit.Gold);
        UIKit.Anchor(right, new Vector2(0.68f, 0f), Vector2.one, Vector2.zero, Vector2.zero);

        var title = UIKit.Label(right, "T", "YOUR HOLD", 18, UIKit.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
        UIKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -14f), new Vector2(300f, 24f));

        _breakdown = UIKit.Label(right, "Empty", "", 14, UIKit.Muted);
        UIKit.Place(_breakdown.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -46f), new Vector2(330f, 20f));

        _holdList = UIKit.ScrollColumn(right, "HoldList", 4f);
        UIKit.Anchor((RectTransform)_holdList.parent, Vector2.zero, Vector2.one, new Vector2(12f, 170f), new Vector2(-12f, -46f));

        _quote = UIKit.Label(right, "Quote", "", 34, UIKit.Gold, TextAnchor.UpperLeft, FontStyle.Bold);
        UIKit.Place(_quote.rectTransform, new Vector2(0f, 0f), new Vector2(16f, 118f), new Vector2(330f, 40f));

        _quoteSub = UIKit.Label(right, "QuoteSub", "", 12, UIKit.Muted);
        UIKit.Place(_quoteSub.rectTransform, new Vector2(0f, 0f), new Vector2(16f, 96f), new Vector2(330f, 20f));

        _sellAllBtn = UIKit.Btn(right, "SellAll", "SELL EVERYTHING  [SPACE]", SellEverything, UIKit.BtnGo, 17);
        UIKit.Place((RectTransform)_sellAllBtn.transform, new Vector2(0f, 0f), new Vector2(16f, 40f), new Vector2(330f, 46f));

        _status = UIKit.Label(right, "Status", "", 12, UIKit.Good, TextAnchor.UpperCenter);
        UIKit.Place(_status.rectTransform, new Vector2(0f, 0f), new Vector2(16f, 14f), new Vector2(330f, 18f));

        if (!UsingZoMarket && economy == null)
            ShowStatus("No Zo_MarketSystem or SufianS_EconomyManager in the scene.", UIKit.Bad, 9999f);
        else if (player == null)
            ShowStatus("No PlayerManager in the scene.", UIKit.Bad, 9999f);
    }

    void HeadLabel(RectTransform parent, string text, Vector2 anchor, Vector2 pos, float w, TextAnchor align)
    {
        var l = UIKit.Label(parent, text, text, 12, UIKit.Muted, align);
        UIKit.Place(l.rectTransform, anchor, pos, new Vector2(w, 16f));
    }

    void BuildPriceRows()
    {
        for (int i = _priceList.childCount - 1; i >= 0; i--)
        {
            var c = _priceList.GetChild(i);
            c.SetParent(null, false);
            Destroy(c.gameObject);
        }
        _rows.Clear();

        foreach (var q in _quotes)
        {
            var row = UIKit.Round(UIKit.Box(_priceList, "Row_" + q.Id, UIKit.Card), 8f).rectTransform;
            UIKit.Size(row.gameObject, -1f, 58f);
            var r = new Row();

            var name = UIKit.Label(row, "Name", q.DisplayName, 17, UIKit.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
            UIKit.Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(14f, -9f), new Vector2(220f, 22f));

            var range = UIKit.Label(row, "Range", $"usually {UIKit.Money(q.MinPrice)} - {UIKit.Money(q.MaxPrice)}", 11, UIKit.Faint);
            UIKit.Place(range.rectTransform, new Vector2(0f, 1f), new Vector2(14f, -33f), new Vector2(220f, 18f));

            r.Held = UIKit.Label(row, "Held", "", 12, UIKit.Accent);
            UIKit.Place(r.Held.rectTransform, new Vector2(0f, 1f), new Vector2(240f, -11f), new Vector2(120f, 18f));

            r.Price = UIKit.Label(row, "Price", "", 20, UIKit.Gold, TextAnchor.UpperRight, FontStyle.Bold);
            UIKit.Place(r.Price.rectTransform, new Vector2(1f, 1f), new Vector2(-230f, -8f), new Vector2(130f, 24f));

            r.Sell = UIKit.Label(row, "Sell", "", 12, UIKit.Muted, TextAnchor.UpperRight);
            UIKit.Place(r.Sell.rectTransform, new Vector2(1f, 1f), new Vector2(-230f, -33f), new Vector2(130f, 18f));

            r.Trend = UIKit.Label(row, "Trend", "", 12, UIKit.Muted, TextAnchor.UpperLeft);
            UIKit.Place(r.Trend.rectTransform, new Vector2(0f, 1f), new Vector2(240f, -33f), new Vector2(120f, 18f));

            var sparkGo = UIKit.Rect(row, "Spark");
            UIKit.Place(sparkGo, new Vector2(1f, 1f), new Vector2(-104f, -12f), new Vector2(100f, 34f));
            sparkGo.gameObject.AddComponent<CanvasRenderer>();
            r.Spark = sparkGo.gameObject.AddComponent<Sparkline>();
            r.Spark.raycastTarget = false;

            var demandBg = UIKit.Round(UIKit.Box(row, "DemandBg", UIKit.Track), 4f);
            UIKit.Place(demandBg.rectTransform, new Vector2(1f, 1f), new Vector2(-14f, -25f), new Vector2(80f, 9f));
            r.Demand = UIKit.Round(UIKit.Box(demandBg.transform, "Demand", UIKit.Accent), 3f);
            UIKit.Anchor(r.Demand.rectTransform, Vector2.zero, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f));

            _rows[q.Id] = r;
        }
    }

    // ================================================================ refresh

    void Refresh()
    {
        _dirty = false;

        PlayerDataSnapshot data = player != null ? player.GetPlayerData() : default;
        var fish = data.Fish ?? Array.Empty<ItemRecord>();
        var held = new Dictionary<string, int>();
        foreach (var f in fish) if (f.Count > 0) held[f.Id] = (held.TryGetValue(f.Id, out int n) ? n : 0) + f.Count;

        _moneyText.text = player != null ? UIKit.Money(data.Money) : "$--";
        _subHeader.text = player != null
            ? $"{shopBlurb}    -    hold {data.InventoryUsed}/{data.InventoryCapacity}"
            : shopBlurb;

        // price board
        foreach (var q in _quotes)
        {
            if (!_rows.TryGetValue(q.Id, out var r)) continue;
            r.Price.text = UIKit.Money(q.Price);
            r.Sell.text = $"we pay {UIKit.Money(q.SellPrice)}";

            float t = TrendPercent(q.Id);
            r.Trend.text = $"{UIKit.TrendArrow(t)} {Mathf.Abs(t):0.0}%";
            r.Trend.color = UIKit.TrendColor(t);
            r.Spark.LineColor = UIKit.TrendColor(t);
            if (_history.TryGetValue(q.Id, out var h)) r.Spark.SetValues(h);

            // demand relative to supply: 0.5x .. 2x maps across the bar
            float ratio = q.Supply > 0.01f ? q.Demand / q.Supply : 2f;
            float d = Mathf.InverseLerp(0.5f, 2f, ratio);
            r.Demand.rectTransform.anchorMax = new Vector2(Mathf.Max(0.04f, d), 1f);
            r.Demand.color = Color.Lerp(UIKit.Muted, UIKit.Good, d);

            r.Held.text = held.TryGetValue(q.Id, out int c) ? $"in hold: {c}" : "";
        }

        // hold panel
        for (int i = _holdList.childCount - 1; i >= 0; i--)
        {
            var ch = _holdList.GetChild(i);
            ch.SetParent(null, false);
            Destroy(ch.gameObject);
        }

        int quote = 0, count = 0;
        foreach (var kv in held)
        {
            string id = kv.Key;
            int n = kv.Value;
            bool listed = TryQuote(id, out var q);
            int value = listed ? HoldValue(id, n, q) : 0;
            if (listed) { quote += value; count += n; }

            var row = UIKit.Round(UIKit.Box(_holdList, "Hold_" + id, UIKit.Card), 6f).rectTransform;
            UIKit.Size(row.gameObject, -1f, 40f);

            var l = UIKit.Label(row, "N", $"{n}x  {NameOf(id)}", 14, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Anchor(l.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-170f, 0f));

            var v = UIKit.Label(row, "V", listed ? UIKit.Money(value) : "not bought here", 13,
                                listed ? UIKit.Gold : UIKit.Faint, TextAnchor.MiddleRight);
            UIKit.Anchor(v.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-166f, 0f), new Vector2(-82f, 0f));

            var b = UIKit.Btn(row, "Sell", "SELL", () => SellSpecies(id, n), UIKit.BtnWood, 12);
            UIKit.Place((RectTransform)b.transform, new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(70f, 28f));
            b.interactable = listed && CanSell;
        }

        _breakdown.text = held.Count == 0 ? "Empty. Go catch something." : "";
        _quote.text = UIKit.Money(quote);
        _quoteSub.text = count > 0 ? $"{count} fish  -  selling a lot at once pushes prices down" : "";
        _sellAllBtn.interactable = count > 0 && CanSell;
    }

    // ================================================================ helpers

    void PushHistory(SpeciesQuote q)
    {
        if (string.IsNullOrEmpty(q.Id)) return;
        if (!_history.TryGetValue(q.Id, out var list)) _history[q.Id] = list = new List<float>();
        if (list.Count > 0 && Mathf.Approximately(list[list.Count - 1], q.Price)) return;
        list.Add(q.Price);
        while (list.Count > historyLength) list.RemoveAt(0);
    }

    float TrendPercent(string id)
    {
        if (!_history.TryGetValue(id, out var h) || h.Count < 2 || h[0] <= 0f) return 0f;
        return (h[h.Count - 1] - h[0]) / h[0] * 100f;
    }

    bool TryQuote(string id, out SpeciesQuote quote)
    {
        foreach (var q in _quotes) if (q.Id == id) { quote = q; return true; }
        quote = default;
        return false;
    }

    bool IsOnMarket(string id) => TryQuote(id, out _);

    string NameOf(string id) => TryQuote(id, out var q) && !string.IsNullOrEmpty(q.DisplayName) ? q.DisplayName : id;

    void ShowStatus(string msg, Color color, float seconds = 3f)
    {
        if (_status == null) return;
        _status.text = msg;
        _status.color = color;
        _statusTimer = seconds;
    }

    void SetVisible(bool on)
    {
        _group.alpha = on ? 1f : 0f;
        _group.blocksRaycasts = on;
        _group.interactable = on;
    }
}
