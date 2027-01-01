using System.Drawing.Drawing2D;

namespace ValoTracker;

/// <summary>Skins en vente, côte à côte. Un clic ajoute le skin à ta liste ou l'en retire.</summary>
public sealed class ShopGrid : Control
{
    const int Space = 12, CardH = 176;
    List<ShopOffer> _offers = new();
    Func<string, bool> _wished = _ => false;
    int _hover = -1;
    public event Action<ShopOffer> Toggled;

    public ShopGrid()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top; Height = CardH + 8;
    }

    public void Set(List<ShopOffer> offers, Func<string, bool> wished) { _offers = offers; _wished = wished; Invalidate(); }

    internal static string Vp(int price) => price.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " VP";

    Rectangle Card(int i)
    {
        int n = Math.Max(4, _offers.Count);
        float w = (Width - Space * (n - 1)) / (float)n;
        return new Rectangle((int)(i * (w + Space)), 0, (int)w - 1, CardH);
    }
    int At(Point p) { for (int i = 0; i < _offers.Count; i++) if (Card(i).Contains(p)) return i; return -1; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int h = At(e.Location);
        if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (At(e.Location) is >= 0 and var i) Toggled?.Invoke(_offers[i]); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const TextFormatFlags L = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        for (int i = 0; i < _offers.Count; i++)
        {
            var o = _offers[i];
            var c = Card(i);
            bool wished = _wished(o.Skin);
            var tier = o.Color == null ? Theme.Muted : SkinCatalog.ParseColor(o.Color);
            Theme.FillRound(g, Theme.Mix(i == _hover ? Theme.SurfaceHi : Theme.Surface, tier, 0.10f), c, 16);
            if (WebImages.Get(o.Icon, 200, 76) is { } img)
            {
                float k = Math.Min(1, (c.Width - 24) / 200f);
                g.DrawImage(img, c.X + (c.Width - 200 * k) / 2, c.Y + 34 + 38 * (1 - k), 200 * k, 76 * k);
            }
            TextRenderer.DrawText(g, wished ? "♥ surveillé" : i == _hover ? "+ surveiller" : o.Tier ?? "", Theme.SmallBold, new Rectangle(c.X + 12, c.Y + 9, c.Width - 24, 18), wished ? Theme.Win : Theme.Muted, L);
            TextRenderer.DrawText(g, o.Name, Theme.BodyBold, new Rectangle(c.X + 12, c.Y + 120, c.Width - 24, 22), Theme.Text, L);
            TextRenderer.DrawText(g, Vp(o.Price) + (o.Full > 0 ? $"  au lieu de {Vp(o.Full)}" : ""), Theme.Body, new Rectangle(c.X + 12, c.Y + 143, c.Width - 24, 20), o.Full > 0 ? Theme.Win : Theme.Muted, L);
        }
    }
}

/// <summary>Alerte : un skin de ta liste est en vente.</summary>
public sealed class ShopCard : CornerCard
{
    readonly List<ShopOffer> _found;

    public static void Show(List<ShopOffer> found) => new ShopCard(found.Take(3).ToList()).Open();

    ShopCard(List<ShopOffer> found) : base("Boutique Looker", 30)
    {
        _found = found;
    }

    float K => DeviceDpi / 96f;
    Rectangle R(float x, float y, float w, float h) => new((int)(x * K), (int)(y * K), (int)(w * K), (int)(h * K));
    void Open() => ShowInCorner(R(0, 0, 400, 60 + _found.Count * 78 + 10).Size);

    protected override void Draw(Graphics g)
    {
        const TextFormatFlags L = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        if (Brand.Logo != null) g.DrawImage(Brand.Logo, R(20, 18, 26, 26));
        TextRenderer.DrawText(g, "DANS TA BOUTIQUE", Theme.Section, R(54, 18, 320, 26), Theme.Win, L);
        for (int i = 0; i < _found.Count; i++)
        {
            var o = _found[i];
            int y = 58 + i * 78;
            Theme.FillRound(g, Theme.Surface, R(20, y, 360, 68), 14 * K);
            if (WebImages.Get(o.Icon, 110, 50) is { } img) g.DrawImage(img, R(30, y + 9, 110, 50));
            TextRenderer.DrawText(g, o.Name, Theme.BodyBold, R(150, y + 12, 222, 22), Theme.Text, L);
            TextRenderer.DrawText(g, ShopGrid.Vp(o.Price), Theme.Body, R(150, y + 35, 222, 20), Theme.Muted, L);
        }
    }
}
