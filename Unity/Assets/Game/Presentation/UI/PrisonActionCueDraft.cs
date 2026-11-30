using Mongscape.Domain;
using Mongscape.Presentation.Map;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // Prison remake mock only: a rough stand-in for the shared action cue (owner 2026-12-01; the real one is
    // feature/action-cues and replaces this). Bottom centre, short: shows about 1 s before a move is needed and goes as soon
    // as the move is made (or the moment has passed).
    //   the search: "숙여!" from 1 s before the light reaches the door until the runner is crouched.
    //   each beam:  ankle "점프!", chest "숙여!", sweep "옆으로!" from 1 s before it until cleared.
    public sealed class PrisonActionCueDraft : MonoBehaviour
    {
        private enum Cue { None, Duck, Jump, Side }
        private const float Lead = 1f;
        private RunSession session;
        private UiRoot ui;
        private VisualElement box;
        private Label text;
        private ShapeElement icon;
        private Cue shown = Cue.None;
        public string Current => shown == Cue.None ? "" : text.text;

        public void Configure(RunSession run)
        {
            session = run;
            ui = new UiRoot(gameObject, "PrisonActionCue", 120);
            box = UiTokens.Box(960 - 230, 1080 - 230, 460, 132); UiTokens.Radius(box, 28);
            box.style.backgroundColor = UiTokens.A(UiTokens.Panel, .9f); UiTokens.Border(box, 5, UiTokens.Accent);
            box.style.flexDirection = FlexDirection.Row; box.style.alignItems = Align.Center; box.style.justifyContent = Justify.Center;
            icon = new ShapeElement(Arrow(Cue.Duck)); icon.style.width = 96; icon.style.height = 96; icon.style.marginRight = 18;
            text = UiTokens.Label("", 72, UiTokens.Accent);
            box.Add(icon); box.Add(text); ui.Frame.Add(box);
            UiTokens.Show(box, false);
        }

        private void LateUpdate()
        {
            if (session == null) return;
            ui.Layout();
            var cue = session.Flow.State == GameFlowState.Running && !session.Paused ? Want() : Cue.None;
            if (cue != shown)
            {
                shown = cue;
                UiTokens.Show(box, cue != Cue.None);
                if (cue != Cue.None) { text.text = cue == Cue.Jump ? "점프!" : cue == Cue.Side ? "옆으로!" : "숙여!"; icon.SetPainter(Arrow(cue)); }
            }
            // A small pop as it appears.
            if (cue != Cue.None) box.style.scale = new Scale(Vector3.one * (1f + .06f * Mathf.Sin(Time.unscaledTime * 10f)));
        }

        private Cue Want()
        {
            var course = session.Prison; var runner = session.Runner;
            if (course.Holding)
                return !course.Hidden && course.HoldClock >= course.Lead - Lead && !course.Spotted[course.Set] ? Cue.Duck : Cue.None;
            int sequence = RouteSurface.SequenceAt(runner.Z);
            float z = PrisonCourse.CorridorZ(PrisonCourse.BranchIndex(RouteSurface.ActivePlan, sequence), runner.Z - sequence * RouteSurface.Length, out _);
            if (z < 0f || runner.Stumbling) return Cue.None;
            float speed = Mathf.Max(1f, session.CurrentSpeed);
            foreach (var beam in PrisonLasers.Layout(course.Visit))
            {
                float ahead = (beam.Z - z) / speed;
                if (ahead <= 0f) continue;
                if (ahead > Lead) return Cue.None;
                bool clear = !PrisonLasers.Touches(beam, runner.Y > .15f, runner.Crouching, runner.X, session.Elapsed + ahead);
                if (clear) return Cue.None;
                return beam.Kind == LaserKind.Ankle ? Cue.Jump : beam.Kind == LaserKind.Chest ? Cue.Duck : Cue.Side;
            }
            return Cue.None;
        }

        // Duck: a thick arrow down onto a bar. Jump: up over a bar. Side: a double arrow left and right.
        private static System.Action<Painter2D, Rect> Arrow(Cue cue) => (p, r) =>
        {
            float s = Mathf.Min(r.width, r.height); var o = new Vector2(r.center.x - s / 2, r.center.y - s / 2);
            var c = UiTokens.Accent;
            Vector2 P(float x, float y) => o + new Vector2(s * x, s * y);
            if (cue == Cue.Side)
            {
                UiIcons.Line(p, P(.18f, .5f), P(.82f, .5f), s * .12f, c);
                UiIcons.Polygon(p, c, P(.04f, .5f), P(.3f, .26f), P(.3f, .74f));
                UiIcons.Polygon(p, c, P(.96f, .5f), P(.7f, .26f), P(.7f, .74f));
                return;
            }
            bool up = cue == Cue.Jump;
            UiIcons.RoundRect(p, new Rect(o.x + s * .08f, o.y + (up ? s * .84f : s * .84f), s * .84f, s * .1f), s * .05f, UiTokens.Danger);
            UiIcons.Line(p, P(.5f, up ? .7f : .1f), P(.5f, up ? .28f : .52f), s * .14f, c);
            if (up) UiIcons.Polygon(p, c, P(.5f, .04f), P(.24f, .34f), P(.76f, .34f));
            else UiIcons.Polygon(p, c, P(.5f, .78f), P(.24f, .48f), P(.76f, .48f));
        };
    }
}
