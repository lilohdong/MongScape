using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // A vector drawing element: flat filled shapes, at most two colours, no outlines (style guide 5).
    public sealed class ShapeElement : VisualElement
    {
        Action<Painter2D, Rect> draw;
        public ShapeElement(Action<Painter2D, Rect> painter)
        {
            pickingMode = PickingMode.Ignore; draw = painter;
            generateVisualContent += ctx => draw?.Invoke(ctx.painter2D, contentRect);
        }
        public void SetPainter(Action<Painter2D, Rect> painter) { draw = painter; MarkDirtyRepaint(); }
    }

    public static class UiIcons
    {
        static Angle D(float degrees) => Angle.Degrees(degrees);
        public static ShapeElement Make(float x, float y, float size, Action<Painter2D, Rect> painter)
        {
            var e = new ShapeElement(painter);
            UiTokens.Absolute(e, x, y, size, size);
            return e;
        }
        public static void Circle(Painter2D p, Vector2 c, float r, Color color)
        {
            p.fillColor = color; p.BeginPath(); p.Arc(c, r, D(0), D(360)); p.ClosePath(); p.Fill();
        }
        public static void Ellipse(Painter2D p, Vector2 c, float rx, float ry, Color color)
        {
            p.fillColor = color; p.BeginPath();
            for (int i = 0; i <= 32; i++) { float a = i / 32f * Mathf.PI * 2; var v = c + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry); if (i == 0) p.MoveTo(v); else p.LineTo(v); }
            p.ClosePath(); p.Fill();
        }
        public static void Ring(Painter2D p, Vector2 c, float r, float width, Color color, float fromDeg = 0, float toDeg = 360)
        {
            p.strokeColor = color; p.lineWidth = width; p.lineCap = LineCap.Round; p.BeginPath(); p.Arc(c, r, D(fromDeg), D(toDeg)); p.Stroke();
        }
        public static void RoundRect(Painter2D p, Rect r, float radius, Color color)
        {
            radius = Mathf.Min(radius, r.width / 2, r.height / 2);
            p.fillColor = color; p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + radius, r.yMin));
            p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), radius);
            p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), radius);
            p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMin), radius);
            p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), radius);
            p.ClosePath(); p.Fill();
        }
        public static void Line(Painter2D p, Vector2 a, Vector2 b, float width, Color color)
        {
            p.strokeColor = color; p.lineWidth = width; p.lineCap = LineCap.Round; p.BeginPath(); p.MoveTo(a); p.LineTo(b); p.Stroke();
        }
        public static void Polygon(Painter2D p, Color color, params Vector2[] points)
        {
            p.fillColor = color; p.BeginPath(); p.MoveTo(points[0]); for (int i = 1; i < points.Length; i++) p.LineTo(points[i]); p.ClosePath(); p.Fill();
        }

        // Handcuffs for the warning slots (style guide 5-1): two separate rings, a filled lock box on each, two chain links between.
        // The rings stay one ring diameter apart so the icon never reads as glasses or an infinity sign at 3 m.
        public static Action<Painter2D, Rect> Handcuffs(Func<Color> color) => (p, r) =>
        {
            // Same proportions as the approved mockup (ui-review/tools/ui.py ic_cuff).
            float s = Mathf.Min(r.width, r.height); var c = r.center; Color col = color();
            // cy sits so the whole shape (lock boxes to ring bottoms) is centred on the rect.
            float rr = s * .2f, w = Mathf.Max(6, s * .09f), cy = c.y + s * .05f;
            foreach (float cx in new[] { c.x - s * .29f, c.x + s * .29f })
            {
                Ring(p, new Vector2(cx, cy), rr - w / 2, w, col);
                RoundRect(p, Rect.MinMaxRect(cx - s * .11f, cy - rr - s * .1f, cx + s * .11f, cy - rr + s * .05f), s * .03f, col);
            }
            float ly = cy - rr - s * .03f, lw = Mathf.Max(4, s * .05f);
            foreach (float lx in new[] { c.x - s * .075f, c.x + s * .075f })
            {
                p.strokeColor = col; p.lineWidth = lw; p.BeginPath();
                for (int i = 0; i <= 24; i++) { float t = i / 24f * Mathf.PI * 2; var v = new Vector2(lx + Mathf.Cos(t) * (s * .085f - lw / 2), ly + Mathf.Sin(t) * (s * .06f - lw / 2)); if (i == 0) p.MoveTo(v); else p.LineTo(v); }
                p.ClosePath(); p.Stroke();
            }
        };

        // The monkey everywhere (rescued monkeys, me, costs), as in the mockups (ui.py ic_monkey): face plate ears,
        // brown head, apricot face, dark eyes, an orange prisoner belt line under the chin.
        public static Action<Painter2D, Rect> Monkey(Func<Color> tint = null) => (p, r) =>
        {
            float s = Mathf.Min(r.width, r.height); var c = r.center + new Vector2(0, -s * .06f); float rr = s * .42f * .82f;
            Color fur = tint?.Invoke() ?? UiTokens.MonkeyFur; bool flat = tint != null;
            Color face = flat ? fur : UiTokens.MonkeyFace;
            Ellipse(p, c + new Vector2(-rr * 1.1f, -rr * .1f), rr * .35f, rr * .35f, face);
            Ellipse(p, c + new Vector2(rr * 1.1f, -rr * .1f), rr * .35f, rr * .35f, face);
            Circle(p, c, rr, fur);
            if (flat) return;
            Ellipse(p, c + new Vector2(0, rr * .25f), rr * .72f, rr * .6f, face);
            Ellipse(p, c + new Vector2(-rr * .3f, 0), rr * .14f, rr * .15f, new Color(.03f, .02f, .01f));
            Ellipse(p, c + new Vector2(rr * .3f, 0), rr * .14f, rr * .15f, new Color(.03f, .02f, .01f));
            RoundRect(p, Rect.MinMaxRect(c.x - rr * .8f, c.y + rr * .95f, c.x + rr * .8f, c.y + rr * 1.12f), 0, UiTokens.PrisonerOrange);
        };

        // The chasers on the chase bar are faces, like the lion (owner 2026-12-01: the warden's cap with a key badge read as
        // a key at bar size). Same head and outline for both; the hat and the face tell them apart at 32 px:
        //   police: a tall navy peaked cap with a small gold badge, round friendly eyes.
        //   warden: a flat iron-grey cap with a black brim, thick frowning brows and a black moustache.
        private static readonly Color Skin = UiTokens.Hex(0xE6914A), Outline = UiTokens.Hex(0x0E171F), WardenGrey = UiTokens.Hex(0x8A949C);
        private static void Head(Painter2D p, Vector2 o, float s)
        {
            Circle(p, o + new Vector2(s * .5f, s * .6f), s * .34f, Outline);
            Circle(p, o + new Vector2(s * .5f, s * .6f), s * .29f, Skin);
            // Ears.
            Circle(p, o + new Vector2(s * .2f, s * .62f), s * .07f, Skin);
            Circle(p, o + new Vector2(s * .8f, s * .62f), s * .07f, Skin);
        }
        public static Action<Painter2D, Rect> PoliceFace => (p, r) =>
        {
            float s = Mathf.Min(r.width, r.height); var o = new Vector2(r.center.x - s / 2, r.center.y - s / 2);
            Head(p, o, s);
            Circle(p, o + new Vector2(s * .4f, s * .64f), s * .05f, Outline);
            Circle(p, o + new Vector2(s * .6f, s * .64f), s * .05f, Outline);
            Ring(p, o + new Vector2(s * .5f, s * .7f), s * .1f, s * .035f, Outline, 30, 150);
            // Tall peaked cap: navy crown wider at the top, light blue band, gold badge.
            var crown = new[] { o + new Vector2(s * .2f, s * .44f), o + new Vector2(s * .08f, s * .16f), o + new Vector2(s * .5f, s * .04f), o + new Vector2(s * .92f, s * .16f), o + new Vector2(s * .8f, s * .44f) };
            p.strokeColor = Outline; p.lineWidth = s * .06f; p.lineJoin = LineJoin.Round;
            p.BeginPath(); p.MoveTo(crown[0]); for (int i = 1; i < crown.Length; i++) p.LineTo(crown[i]); p.ClosePath(); p.Stroke();
            Polygon(p, UiTokens.HatNavy, crown);
            RoundRect(p, new Rect(o.x + s * .16f, o.y + s * .38f, s * .68f, s * .1f), s * .04f, UiTokens.HatBrim);
            Circle(p, o + new Vector2(s * .5f, s * .25f), s * .05f, UiTokens.WarnHi);
        };
        public static Action<Painter2D, Rect> WardenFace => (p, r) =>
        {
            float s = Mathf.Min(r.width, r.height); var o = new Vector2(r.center.x - s / 2, r.center.y - s / 2);
            Head(p, o, s);
            // Thick frowning brows, small eyes, a wide black moustache.
            Line(p, o + new Vector2(s * .31f, s * .54f), o + new Vector2(s * .45f, s * .59f), s * .07f, Outline);
            Line(p, o + new Vector2(s * .69f, s * .54f), o + new Vector2(s * .55f, s * .59f), s * .07f, Outline);
            Circle(p, o + new Vector2(s * .4f, s * .65f), s * .035f, Outline);
            Circle(p, o + new Vector2(s * .6f, s * .65f), s * .035f, Outline);
            Polygon(p, Outline, o + new Vector2(s * .28f, s * .8f), o + new Vector2(s * .4f, s * .72f), o + new Vector2(s * .5f, s * .75f), o + new Vector2(s * .6f, s * .72f), o + new Vector2(s * .72f, s * .8f), o + new Vector2(s * .5f, s * .79f));
            // Flat iron-grey cap with a black brim, no badge.
            var crown = new[] { o + new Vector2(s * .18f, s * .42f), o + new Vector2(s * .16f, s * .18f), o + new Vector2(s * .84f, s * .18f), o + new Vector2(s * .82f, s * .42f) };
            p.strokeColor = Outline; p.lineWidth = s * .06f; p.lineJoin = LineJoin.Round;
            p.BeginPath(); p.MoveTo(crown[0]); for (int i = 1; i < crown.Length; i++) p.LineTo(crown[i]); p.ClosePath(); p.Stroke();
            Polygon(p, WardenGrey, crown);
            RoundRect(p, new Rect(o.x + s * .1f, o.y + s * .38f, s * .8f, s * .1f), s * .04f, Outline);
        };

        // Shield shown for 0.6 s over the runner on the chase bar when it pushes the chaser back.
        public static Action<Painter2D, Rect> Shield => (p, r) =>
        {
            float s = Mathf.Min(r.width, r.height); var o = new Vector2(r.center.x - s / 2, r.center.y - s / 2);
            Polygon(p, UiTokens.Cool, o + new Vector2(s * .5f, s * .06f), o + new Vector2(s * .88f, s * .2f), o + new Vector2(s * .8f, s * .62f), o + new Vector2(s * .5f, s * .94f), o + new Vector2(s * .2f, s * .62f), o + new Vector2(s * .12f, s * .2f));
            Polygon(p, UiTokens.Text, o + new Vector2(s * .5f, s * .2f), o + new Vector2(s * .72f, s * .28f), o + new Vector2(s * .66f, s * .58f), o + new Vector2(s * .5f, s * .78f));
        };

        public static Action<Painter2D, Rect> Trophy(Color color) => (p, r) =>
        {
            float s = Mathf.Min(r.width, r.height); var o = new Vector2(r.center.x - s / 2, r.center.y - s / 2);
            Polygon(p, color, o + new Vector2(s * .22f, s * .12f), o + new Vector2(s * .78f, s * .12f), o + new Vector2(s * .7f, s * .5f), o + new Vector2(s * .5f, s * .62f), o + new Vector2(s * .3f, s * .5f));
            Ring(p, o + new Vector2(s * .22f, s * .3f), s * .12f, s * .07f, color, 90, 270);
            Ring(p, o + new Vector2(s * .78f, s * .3f), s * .12f, s * .07f, color, -90, 90);
            RoundRect(p, new Rect(o.x + s * .45f, o.y + s * .6f, s * .1f, s * .16f), 0, color);
            RoundRect(p, new Rect(o.x + s * .3f, o.y + s * .76f, s * .4f, s * .12f), s * .03f, color);
        };

        // The person to stand like on the tracking-lost screen: the calibration READY stance, facing the camera,
        // feet hip width apart and arms hanging a little away from the body.
        public static Action<Painter2D, Rect> Person(Func<Color> color) => (p, r) =>
        {
            float h = r.height, cx = r.center.x, y0 = r.yMin; Color c = color();
            float limb = h * .075f;
            Circle(p, new Vector2(cx, y0 + h * .085f), h * .075f, c);
            RoundRect(p, new Rect(cx - h * .1f, y0 + h * .18f, h * .2f, h * .36f), h * .05f, c);
            Line(p, new Vector2(cx - h * .12f, y0 + h * .22f), new Vector2(cx - h * .19f, y0 + h * .5f), limb, c);
            Line(p, new Vector2(cx + h * .12f, y0 + h * .22f), new Vector2(cx + h * .19f, y0 + h * .5f), limb, c);
            Line(p, new Vector2(cx - h * .06f, y0 + h * .52f), new Vector2(cx - h * .09f, y0 + h * .96f), limb * 1.1f, c);
            Line(p, new Vector2(cx + h * .06f, y0 + h * .52f), new Vector2(cx + h * .09f, y0 + h * .96f), limb * 1.1f, c);
        };

        // Dashed ellipse (where to stand).
        public static void DashedEllipse(Painter2D p, Vector2 c, float rx, float ry, float width, Color color, int dashes = 28)
        {
            p.strokeColor = color; p.lineWidth = width; p.lineCap = LineCap.Round;
            for (int i = 0; i < dashes; i++)
            {
                float a0 = i / (float)dashes * Mathf.PI * 2, a1 = (i + .55f) / dashes * Mathf.PI * 2;
                p.BeginPath();
                for (int k = 0; k <= 4; k++) { float a = Mathf.Lerp(a0, a1, k / 4f); var v = c + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry); if (k == 0) p.MoveTo(v); else p.LineTo(v); }
                p.Stroke();
            }
        }

        // The in-play distance icon (no text): the camera picture's four corners and the player in it. Too close: the
        // figure overflows the corners (head and feet cut) and the corner arrows point in, like "exit full screen" (get
        // smaller: step back). Too far: a small figure and the arrows point out, like "full screen" (get bigger: come closer).
        public static Action<Painter2D, Rect> Distance(Func<bool> tooClose, Color badge, Color ink, Color cut) => (p, r) =>
        {
            float s = Mathf.Min(r.width, r.height); var o = new Vector2(r.center.x - s / 2, r.center.y - s / 2);
            RoundRect(p, new Rect(o.x, o.y, s, s), s * .2f, badge);
            bool close = tooClose();
            // Picture corners.
            float inset = s * .2f, len = s * .16f, w = s * .055f;
            Rect f = new Rect(o.x + inset, o.y + inset, s - inset * 2, s - inset * 2);
            foreach (var c in new[] { new Vector2(f.xMin, f.yMin), new Vector2(f.xMax, f.yMin), new Vector2(f.xMin, f.yMax), new Vector2(f.xMax, f.yMax) })
            {
                float dx = c.x < f.center.x ? 1 : -1, dy = c.y < f.center.y ? 1 : -1;
                Line(p, c, c + new Vector2(dx * len, 0), w, ink); Line(p, c, c + new Vector2(0, dy * len), w, ink);
            }
            // The player. Too close: taller than the picture, red cut lines where the head and the feet leave it. Too far: a
            // third of it, with a faint full-size figure showing how big it should be.
            if (!close) { float g = f.height * .94f; Person(() => new Color(ink.r, ink.g, ink.b, .28f))(p, new Rect(f.center.x - g * .3f, f.center.y - g * .5f, g * .6f, g)); }
            float h = close ? f.height * 1.32f : f.height * .36f;
            Person(() => ink)(p, new Rect(f.center.x - h * .3f, f.center.y - h * .5f, h * .6f, h));
            if (close) foreach (float y in new[] { f.yMin, f.yMax }) Line(p, new Vector2(f.xMin + s * .08f, y), new Vector2(f.xMax - s * .08f, y), w * 1.1f, cut);
            // Corner arrows: in when too close, out when too far.
            foreach (var c in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
            {
                Vector2 from = r.center + c * (s * (close ? .47f : .17f)), to = r.center + c * (s * (close ? .36f : .3f));
                Vector2 dir = (to - from).normalized, side = new Vector2(-dir.y, dir.x);
                Line(p, from, to - dir * s * .03f, w * .9f, ink);
                Polygon(p, ink, to + dir * s * .02f, to - dir * s * .07f + side * s * .055f, to - dir * s * .07f - side * s * .055f);
            }
        };

        // Pause sign (two bars) for the X-arms progress circle.
        public static Action<Painter2D, Rect> PauseBars(Color color) => (p, r) =>
        {
            float s = Mathf.Min(r.width, r.height); var o = new Vector2(r.center.x - s / 2, r.center.y - s / 2);
            RoundRect(p, new Rect(o.x + s * .3f, o.y + s * .25f, s * .14f, s * .5f), s * .03f, color);
            RoundRect(p, new Rect(o.x + s * .56f, o.y + s * .25f, s * .14f, s * .5f), s * .03f, color);
        };
    }
}
