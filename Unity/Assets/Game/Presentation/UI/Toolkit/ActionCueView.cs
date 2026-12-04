using Mongscape.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // The action cue at the bottom middle of the run screen (owner 2026-12-01): a picture of the move (or the key cap for
    // keyboard play) and one short word, e.g. "점프!", "숙여!", "만세!". Reading size (52 px, above the 30 to 34 px body
    // text) without looking like a button. It stays between the webcam corner and the zoo mirror on the left and the pose
    // window on the right, under nothing else (CameraLayoutTests). No sound or sparkle: a done cue only turns green.
    public sealed class ActionCueView
    {
        // The widest the cue can get, in the 1920x1080 layout: centred, 36 px above the bottom edge.
        public const float Height = 128f, MaxWidth = 760f, Bottom = 36f;
        public static Rect Area => new Rect(960 - MaxWidth / 2, 1080 - Bottom - Height, MaxWidth, Height);
        public const int WordSize = 52, KeySize = 44;
        // What the cue must keep clear of, in the 1920x1080 layout (RunHudView's places; CameraLayoutTests, ActionCueTests).
        public static readonly (string What, Rect Rect)[] Neighbours =
        {
            ("webcam corner", new Rect(15, 873, 318, 192)),                          // HUDPresenter.CameraKeepOut x 1.5 (pause, result)
            ("pose window", new Rect(1920 - 36 - 294, 1080 - 36 - 218, 294, 218)),
            ("distance badge", new Rect(1920 - 36 - 150, 1080 - 36 - 218 - 150 - 14, 150, 150)),
            ("zoo mirror", new Rect(230 - 180, 830 - 180, 360, 360)),                // at its largest
            ("tutorial demo", new Rect(36, 711, 315, 345)),                          // TutorialDirector's mirror monkey (x 1.5)
            ("score", new Rect(36, 32, 484, 200)), ("chase bar", new Rect(640, 124, 640, 80)), ("stair gauge", new Rect(730, 206, 460, 120)),
            ("step signal", StepSignalView.Area),
        };
        public static readonly Color DoneColor = new Color(.45f, 1f, .6f);

        public readonly VisualElement Row, Box;
        readonly ShapeElement icon;
        readonly Label key, word;
        CueAction shownAction = (CueAction)(-1); PlayStyle shownStyle = (PlayStyle)(-1); CuePhase shownPhase = (CuePhase)(-1);
        Color ink = UiTokens.Text;

        public ActionCueView(VisualElement frame)
        {
            var area = Area;
            Row = UiTokens.Box(area.x, area.y, area.width, area.height);
            Row.style.flexDirection = FlexDirection.Row; Row.style.justifyContent = Justify.Center; Row.style.alignItems = Align.Center;
            Row.name = "action-cue";
            Box = new VisualElement { pickingMode = PickingMode.Ignore, name = "action-cue-box" };
            Box.style.flexDirection = FlexDirection.Row; Box.style.alignItems = Align.Center; Box.style.height = Height;
            Box.style.paddingLeft = 24; Box.style.paddingRight = 34;
            Box.style.backgroundColor = UiTokens.A(UiTokens.Panel, .88f); UiTokens.Radius(Box, 28);
            UiTokens.Border(Box, 4, UiTokens.A(UiTokens.PanelEdge, .9f));
            icon = new ShapeElement(DrawIcon); icon.style.width = 104; icon.style.height = 104; icon.style.marginRight = 18;
            key = UiTokens.Label("", KeySize, UiTokens.Deep, TextAnchor.MiddleCenter, false);
            key.style.backgroundColor = UiTokens.Text; UiTokens.Radius(key, 14);
            key.style.paddingLeft = key.style.paddingRight = 20; key.style.height = 76; key.style.minWidth = 76; key.style.marginRight = 22;
            key.style.borderBottomWidth = 7; key.style.borderBottomColor = UiTokens.TextDim;
            word = UiTokens.Label("", WordSize, UiTokens.Text);
            Box.Add(icon); Box.Add(key); Box.Add(word); Row.Add(Box);
            Row.style.display = DisplayStyle.None;
            frame.Add(Row);
        }

        // scale: 1 in play; the tutorial shows a move the demo monkey has no clip for at TutorialScale (grown from the bottom).
        public const float TutorialScale = 1.5f;
        float shownScale = 1f;
        public void Render(bool show, CueAction action, PlayStyle style, CuePhase phase, float alpha, float scale = 1f)
        {
            UiTokens.Show(Row, show);
            if (!show) return;
            if (scale != shownScale)
            {
                shownScale = scale;
                Row.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(100));
                Row.style.scale = new Scale(new Vector3(scale, scale, 1));
            }
            if (action != shownAction || style != shownStyle)
            {
                shownAction = action; shownStyle = style;
                var cap = ActionCueText.Key(action, style);
                key.text = cap ?? ""; UiTokens.Show(key, cap != null); UiTokens.Show(icon, cap == null);
                word.text = ActionCueText.Word(action, style);
                icon.style.width = IconWidth(action, style);
                icon.MarkDirtyRepaint();
            }
            if (phase != shownPhase)
            {
                shownPhase = phase;
                bool done = phase == CuePhase.Done;
                ink = done ? DoneColor : UiTokens.Text;
                word.style.color = ink;
                UiTokens.Border(Box, 4, done ? DoneColor : UiTokens.A(UiTokens.PanelEdge, .9f));
                key.style.backgroundColor = done ? DoneColor : UiTokens.Text;
                icon.MarkDirtyRepaint();
            }
            Row.style.opacity = alpha;
        }

        // The upper-body stair cue shows two figures (arms up, then pulled down), so its picture is wider.
        public static float IconWidth(CueAction action, PlayStyle style) => action == CueAction.Knees && style == PlayStyle.UpperBody ? 176f : 104f;

        // The move, as a stick figure in the cue's colour (mirrored like the pose window: left is the player's left side of
        // the screen).
        void DrawIcon(Painter2D p, Rect r)
        {
            Color c = ink;
            float u = Mathf.Min(r.width, r.height), w = u * .085f;
            Vector2 P(float x, float y) => new Vector2(r.x + x * r.width, r.y + y * r.height);
            void L(float x0, float y0, float x1, float y1) => UiIcons.Line(p, P(x0, y0), P(x1, y1), w, c);
            void Head(float x, float y) => UiIcons.Circle(p, P(x, y), u * .085f, c);
            void Arrow(float x0, float y0, float x1, float y1)
            {
                var a = P(x0, y0); var b = P(x1, y1); var d = (b - a).normalized; var n = new Vector2(-d.y, d.x);
                float s = u * .1f;
                UiIcons.Line(p, a, b - d * s * .8f, w * .8f, c);
                UiIcons.Polygon(p, c, b, b - d * s * 1.4f + n * s, b - d * s * 1.4f - n * s);
            }
            void Legs(float hx, float hy) { L(hx, hy, hx - .1f, .94f); L(hx, hy, hx + .1f, .94f); }
            switch (shownAction)
            {
                case CueAction.Jump:
                    if (shownStyle == PlayStyle.UpperBody)
                    {
                        // Arms out in a T.
                        Head(.5f, .14f); L(.5f, .25f, .5f, .58f); L(.1f, .32f, .9f, .32f); Legs(.5f, .58f);
                    }
                    else
                    {
                        // In the air, knees tucked, above a ground line.
                        Head(.5f, .1f); L(.5f, .2f, .5f, .48f); L(.5f, .24f, .3f, .06f); L(.5f, .24f, .7f, .06f);
                        L(.5f, .48f, .36f, .6f); L(.36f, .6f, .42f, .74f); L(.5f, .48f, .64f, .6f); L(.64f, .6f, .58f, .74f);
                        L(.15f, .95f, .85f, .95f);
                    }
                    break;
                case CueAction.Crouch:
                case CueAction.Hide:
                    // Squatting, with the arrow down over the head.
                    Arrow(.5f, .0f, .5f, .24f);
                    Head(.5f, .38f); L(.5f, .46f, .5f, .68f); L(.5f, .5f, .3f, .64f); L(.5f, .5f, .7f, .64f);
                    L(.5f, .68f, .3f, .76f); L(.3f, .76f, .36f, .94f); L(.5f, .68f, .7f, .76f); L(.7f, .76f, .64f, .94f);
                    break;
                case CueAction.Side when shownStyle == PlayStyle.UpperBody:
                    // The upper body moves lanes by tilting: the body tilted to one side over planted feet (as the rail lean),
                    // the double arrow above saying either way.
                    Head(.68f, .3f); L(.65f, .4f, .5f, .7f); L(.5f, .7f, .4f, .98f); L(.5f, .7f, .6f, .98f);
                    L(.63f, .45f, .52f, .66f); L(.63f, .45f, .82f, .62f);
                    Arrow(.5f, .08f, .04f, .08f); Arrow(.5f, .08f, .96f, .08f);
                    break;
                case CueAction.Side:
                    Head(.5f, .14f); L(.5f, .25f, .5f, .6f); L(.5f, .3f, .38f, .55f); L(.5f, .3f, .62f, .55f); Legs(.5f, .6f);
                    Arrow(.32f, .42f, .0f, .42f); Arrow(.68f, .42f, 1f, .42f);
                    break;
                case CueAction.Fork:
                    // One track splitting left and right.
                    L(.5f, .98f, .5f, .58f); Arrow(.5f, .6f, .12f, .14f); Arrow(.5f, .6f, .88f, .14f);
                    break;
                case CueAction.LeanLeft:
                case CueAction.LeanRight:
                {
                    float s = shownAction == CueAction.LeanLeft ? -1 : 1;
                    // The body tilted to the side over planted feet, the arrow pointing that way.
                    Head(.5f + s * .2f, .16f); L(.5f + s * .16f, .26f, .5f, .62f); Legs(.5f, .62f);
                    L(.5f + s * .14f, .32f, .5f + s * .02f, .55f); L(.5f + s * .14f, .32f, .5f + s * .3f, .5f);
                    Arrow(.5f - s * .08f, .06f, .5f + s * .46f, .06f);
                    break;
                }
                case CueAction.ReachLeft:
                case CueAction.ReachRight:
                {
                    float s = shownAction == CueAction.ReachLeft ? -1 : 1;
                    // One arm straight out toward the wall, an open hand at its end.
                    float cx = .5f - s * .14f;
                    Head(cx, .14f); L(cx, .25f, cx, .6f); L(cx, .3f, cx - s * .12f, .55f); Legs(cx, .6f);
                    L(cx, .3f, cx + s * .5f, .3f); UiIcons.Circle(p, P(cx + s * .56f, .3f), r.width * .07f, c);
                    break;
                }
                case CueAction.Knees:
                    if (shownStyle == PlayStyle.UpperBody)
                    {
                        // Two figures joined by an arrow: both arms straight up over the head, then both elbows pulled down
                        // to the sides (fists at the shoulders).
                        void Body(float x) { Head(x, .3f); L(x, .4f, x, .72f); L(x, .72f, x - .06f, .98f); L(x, .72f, x + .06f, .98f); }
                        Body(.17f); L(.1f, .44f, .24f, .44f); L(.1f, .44f, .07f, .04f); L(.24f, .44f, .27f, .04f);
                        Arrow(.36f, .5f, .64f, .5f);
                        Body(.83f); L(.76f, .44f, .9f, .44f); L(.76f, .44f, .71f, .64f); L(.71f, .64f, .7f, .36f); L(.9f, .44f, .95f, .64f); L(.95f, .64f, .96f, .36f);
                    }
                    else
                    {
                        // One knee up high, the other leg standing.
                        Head(.46f, .12f); L(.46f, .22f, .46f, .56f); L(.46f, .28f, .3f, .46f); L(.46f, .28f, .62f, .4f);
                        L(.46f, .56f, .4f, .94f); L(.46f, .56f, .72f, .56f); L(.72f, .56f, .7f, .8f);
                        Arrow(.88f, .9f, .88f, .46f);
                    }
                    break;
                case CueAction.Swing:
                    // Running arms: one forearm up in front, the other swung back down, an arrow each way.
                    Head(.5f, .14f); L(.5f, .25f, .5f, .6f); Legs(.5f, .6f);
                    L(.5f, .3f, .34f, .42f); L(.34f, .42f, .3f, .2f);
                    L(.5f, .3f, .66f, .42f); L(.66f, .42f, .74f, .58f);
                    Arrow(.12f, .6f, .12f, .14f); Arrow(.9f, .2f, .9f, .66f);
                    break;
                case CueAction.ArmsUp:
                    // Both arms straight up.
                    Head(.5f, .26f); L(.5f, .36f, .5f, .7f); L(.5f, .4f, .34f, .02f); L(.5f, .4f, .66f, .02f);
                    L(.5f, .7f, .4f, .98f); L(.5f, .7f, .6f, .98f);
                    break;
            }
        }
    }
}
