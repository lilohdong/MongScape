using Mongscape.Domain;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mongscape.Presentation
{
    // The running HUD in UI Toolkit (style guide 6 and 7). No text while running: numbers, shapes, colour and sound only.
    //   top left: score, distance, two warning slots (handcuffs)      top middle: rescued monkeys, police chase bar (mine)
    //   top right: the rank strip (row above with its name, my row) and the break-through effect
    //   bottom left: the zoo rear-view mirror slot (render texture set by the zoo)   bottom right: the pose window
    //   middle: the tracking-lost silhouette; screen edges: the warning flash and the chaser-close pulse.
    public sealed class RunHudView
    {
        public readonly UiRoot Root;
        readonly VisualElement frame;
        Label score, distance, monkeys, countdown;
        VisualElement scorePanel, chase, chaseFill, chaseCap, flash, lost, lostPulse, poseWindow, mirror, mirrorRing;
        Image mirrorImage;
        Image poseImage;
        ShapeElement skeleton, lostDrawing, shield, gesture, stairDrawing, distanceIcon;
        DistanceState distanceShown; float distanceAt = -10;
        VisualElement stair;
        float gestureProgress, kneeGauge, stairProgress; bool kneeWarning;
        readonly VisualElement[] slots = new VisualElement[2], slotRings = new VisualElement[2];
        readonly ShapeElement[] slotIcons = new ShapeElement[2];
        readonly bool[] slotFull = new bool[2];
        readonly VisualElement[] edges = new VisualElement[4];
        public readonly RankStripElement Strip;

        int shownScore = -1, shownMeters = -1, shownMonkeys = -1, warnings, shields;
        float scorePopAt = -10, scoreTintUntil = -10, flashAt = -10, clearAt = -10, shieldAt = -10;
        readonly float[] slotFilledAt = { -10, -10 };
        Color flashColor = UiTokens.Danger;
        float now;
        IHudData data;

        public RunHudView(GameObject host)
        {
            Root = new UiRoot(host, "RunHud", 5);
            frame = Root.Frame;
            Build();
            Strip = new RankStripElement(); frame.Add(Strip);
            Root.Visible = false;
        }

        void Build()
        {
            // Edge flash (under everything else).
            var ramp = Ramp();
            for (int i = 0; i < 4; i++)
            {
                var e = new VisualElement { pickingMode = PickingMode.Ignore };
                e.style.position = Position.Absolute; e.style.backgroundImage = ramp;
                e.style.unityBackgroundImageTintColor = UiTokens.Danger;
                const float w = 96; // 60 px band + 36 px blur
                if (i == 0) { e.style.left = 0; e.style.right = 0; e.style.top = 0; e.style.height = w; e.style.rotate = new Rotate(0); }
                edges[i] = e; frame.Add(e);
            }
            // Rotated copies of the same ramp: top band (texture fades downward), bottom, left, right.
            Place(edges[1], 0, 1080 - 96, 1920, 96, 180);
            Place(edges[2], -492, 492, 1080, 96, 270);
            Place(edges[3], 1920 - 588, 492, 1080, 96, 90);
            Place(edges[0], 0, 0, 1920, 96, 0);

            // Score panel (36,32) to (520,258).
            scorePanel = UiTokens.Box(36, 32, 484, 226);
            scorePanel.style.backgroundColor = UiTokens.A(UiTokens.Panel, .82f); UiTokens.Radius(scorePanel, 28);
            UiTokens.Border(scorePanel, 4, UiTokens.A(UiTokens.PanelEdge, .9f));
            frame.Add(scorePanel);
            score = UiTokens.Label("0", 84, UiTokens.Text); UiTokens.Absolute(score, 28, 6, 430, 96); score.style.transformOrigin = new TransformOrigin(0, Length.Percent(50));
            distance = UiTokens.Label("0 m", 44, UiTokens.TextDim, TextAnchor.MiddleRight); UiTokens.Absolute(distance, 230, 108, 226, 92);
            scorePanel.Add(score); scorePanel.Add(distance);
            for (int i = 0; i < 2; i++)
            {
                int k = i;
                var slot = UiTokens.Box(28 + i * 116, 108, 100, 92); UiTokens.Radius(slot, 22);
                slot.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
                // Children sit inside the slot's 4 px border: the ring lies exactly on the slot outline (same size, same
                // radius) and the cuffs fill the inner box, centred, so the slot never shifts or grows when it lights up.
                var ring = UiTokens.Box(-4, -4, 100, 92); UiTokens.Radius(ring, 22); UiTokens.Border(ring, 7, UiTokens.WarnHi); ring.style.display = DisplayStyle.None;
                var icon = new ShapeElement(UiIcons.Handcuffs(() => slotFull[k] ? UiTokens.Panel : UiTokens.A(UiTokens.Text, .42f))); UiTokens.Fill(icon);
                slot.Add(icon); slot.Add(ring);
                slots[i] = slot; slotRings[i] = ring; slotIcons[i] = icon;
                scorePanel.Add(slot);
                SetSlot(i, false);
            }
            shield = UiIcons.Make(56, 60, 120, UiIcons.Shield); shield.style.display = DisplayStyle.None; scorePanel.Add(shield);

            // Top middle: monkeys, then the chase bar.
            var monkeyRow = UiTokens.Box(760, 28, 400, 84);
            monkeyRow.style.flexDirection = FlexDirection.Row; monkeyRow.style.justifyContent = Justify.Center; monkeyRow.style.alignItems = Align.Center;
            var monkeyIcon = new ShapeElement(UiIcons.Monkey()); monkeyIcon.style.width = 72; monkeyIcon.style.height = 72; monkeyIcon.style.marginRight = 14;
            monkeys = UiTokens.Label("0", 72, UiTokens.Text);
            monkeyRow.Add(monkeyIcon); monkeyRow.Add(monkeys); frame.Add(monkeyRow);

            chase = UiTokens.Box(680, 128, 560, 64);
            var track = UiTokens.Box(0, 16, 560, 32); track.style.backgroundColor = UiTokens.A(UiTokens.Deep, .8f); UiTokens.Radius(track, 16);
            UiTokens.Border(track, 3, UiTokens.A(UiTokens.PanelEdge, .9f));
            chaseFill = UiTokens.Box(0, 0, 100, 26); chaseFill.style.backgroundColor = UiTokens.Warn; UiTokens.Radius(chaseFill, 13);
            track.Add(chaseFill);
            chaseCap = UiIcons.Make(0, -4, 72, UiIcons.PoliceCap);
            var runner = UiIcons.Make(560 - 30, -6, 76, UiIcons.Monkey());
            chase.Add(track); chase.Add(runner); chase.Add(chaseCap);
            frame.Add(chase);

            // Under the chase bar: the stair climb (prison and mine). A raised-knee ring that empties as the next step falls
            // late (red and pulsing near the end), and a staircase that lights step by step as the climb goes on.
            stair = UiTokens.Box(960 - 230, 206, 460, 120);
            stair.style.backgroundColor = UiTokens.A(UiTokens.Panel, .82f); UiTokens.Radius(stair, 26);
            UiTokens.Border(stair, 4, UiTokens.A(UiTokens.PanelEdge, .9f));
            stairDrawing = new ShapeElement(DrawStair); UiTokens.Fill(stairDrawing); stair.Add(stairDrawing);
            stair.style.display = DisplayStyle.None; frame.Add(stair);

            // Bottom left: the rear-view mirror slot (the zoo sets the texture and the stage).
            mirror = UiTokens.Box(230 - 140, 830 - 140, 280, 280); UiTokens.Radius(mirror, 999); mirror.style.overflow = Overflow.Hidden;
            mirror.style.backgroundColor = UiTokens.Deep;
            mirrorImage = new Image { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleAndCrop }; UiTokens.Fill(mirrorImage);
            mirror.Add(mirrorImage);
            var glint = new ShapeElement((p, r) => UiIcons.Ring(p, r.center, r.width * .38f, r.width * .05f, UiTokens.A(Color.white, .35f), 200, 250)); UiTokens.Fill(glint);
            mirror.Add(glint);
            mirrorRing = new VisualElement { pickingMode = PickingMode.Ignore }; UiTokens.Fill(mirrorRing); UiTokens.Radius(mirrorRing, 999);
            mirror.Add(mirrorRing);
            mirror.style.display = DisplayStyle.None;
            frame.Add(mirror);

            // Bottom right: the pose window (294 x 218).
            poseWindow = UiTokens.Box(1920 - 36 - 294, 1080 - 36 - 218, 294, 218);
            poseWindow.style.backgroundColor = UiTokens.A(UiTokens.Panel, .9f); UiTokens.Radius(poseWindow, 18); poseWindow.style.overflow = Overflow.Hidden;
            UiTokens.Border(poseWindow, 4, UiTokens.PanelEdge);
            poseImage = new Image { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleAndCrop }; UiTokens.Fill(poseImage);
            // Mirrored like a mirror.
            poseImage.style.scale = new Scale(new Vector3(-1, 1, 1));
            skeleton = new ShapeElement(DrawSkeleton); UiTokens.Fill(skeleton);
            poseWindow.Add(poseImage); poseWindow.Add(skeleton);
            frame.Add(poseWindow);
            // X arms held (plan 6-7a): a 96 px circle on the pose window's top-left corner fills clockwise in accent.
            gesture = UiIcons.Make(1920 - 36 - 294 - 48, 1080 - 36 - 218 - 48, 96, (p, r) =>
            {
                UiIcons.Circle(p, r.center, r.width / 2, UiTokens.A(UiTokens.Panel, .92f));
                if (gestureProgress > 0) UiIcons.Ring(p, r.center, r.width * .4f, r.width * .14f, UiTokens.Accent, -90, -90 + 360 * Mathf.Clamp01(gestureProgress));
                UiIcons.PauseBars(UiTokens.Text)(p, new Rect(r.x + r.width * .25f, r.y + r.height * .25f, r.width * .5f, r.height * .5f));
            });
            gesture.style.display = DisplayStyle.None; frame.Add(gesture);
            // Too close / too far (no text, owner's rule): a 150 px badge right above the pose window, next to the player's
            // own picture, so the eye finds it where the body is shown.
            distanceIcon = UiIcons.Make(1920 - 36 - 150, 1080 - 36 - 218 - 150 - 14, 150, UiIcons.Distance(() => distanceShown == DistanceState.TooClose, UiTokens.Warn, UiTokens.Deep, UiTokens.Danger));
            distanceIcon.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
            distanceIcon.style.display = DisplayStyle.None; frame.Add(distanceIcon);

            // Middle: tracking lost (style guide 6-4).
            lost = new VisualElement { pickingMode = PickingMode.Ignore }; UiTokens.Fill(lost); lost.style.backgroundColor = UiTokens.Dim(UiTokens.Deep, .62f);
            lostPulse = new ShapeElement((p, r) =>
            {
                float t = Mathf.Repeat(now, 1f);
                UiIcons.Ring(p, new Vector2(960, 560), 330 + 40 * t, 18, UiTokens.A(UiTokens.Accent, .3f * (1 - t)));
            });
            UiTokens.Fill(lostPulse);
            lostDrawing = new ShapeElement((p, r) =>
            {
                UiIcons.DashedEllipse(p, new Vector2(960, 560), 250, 330, 10, UiTokens.Accent);
            });
            UiTokens.Fill(lostDrawing);
            // The person is drawn opaque and the whole shape faded to 92%, so overlapping limbs leave no brighter seams.
            var person = new ShapeElement((p, r) => UiIcons.Person(() => UiTokens.Text)(p, new Rect(960 - 200, 560 - 280, 400, 560)));
            UiTokens.Fill(person); person.style.opacity = .92f; lostDrawing.Add(person);
            lost.Add(lostPulse); lost.Add(lostDrawing); lost.style.display = DisplayStyle.None;
            frame.Add(lost);

            countdown = UiTokens.Label("", 260, UiTokens.Accent, TextAnchor.MiddleCenter); UiTokens.Absolute(countdown, 660, 340, 600, 320);
            countdown.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
            frame.Add(countdown);

            flash = new VisualElement { pickingMode = PickingMode.Ignore }; UiTokens.Fill(flash); flash.style.backgroundColor = UiTokens.Alarm; flash.style.opacity = 0;
            frame.Add(flash);
        }

        static void Place(VisualElement e, float x, float y, float w, float h, float deg)
        {
            e.style.left = x; e.style.top = y; e.style.width = w; e.style.height = h; e.style.right = StyleKeyword.Auto;
            e.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
            e.style.rotate = new Rotate(Angle.Degrees(deg));
        }

        static Texture2D ramp;
        // Solid at the top row, fading to clear downward (the band of light along a screen edge).
        static Texture2D Ramp()
        {
            if (ramp != null) return ramp;
            ramp = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < 64; i++) { float d = 1 - i / 63f; ramp.SetPixel(0, i, new Color(1, 1, 1, i >= 24 ? 1 : Mathf.Pow(i / 24f, 1.6f))); }
            ramp.Apply(); return ramp;
        }

        void SetSlot(int i, bool full)
        {
            slotFull[i] = full;
            slots[i].style.backgroundColor = full ? UiTokens.Warn : UiTokens.A(UiTokens.Deep, .55f);
            UiTokens.Border(slots[i], 4, full ? UiTokens.WarnHi : UiTokens.TextDim);
            slotIcons[i].MarkDirtyRepaint();
        }

        public void ResetRun()
        {
            shownScore = shownMeters = shownMonkeys = -1; warnings = 0; shields = 0;
            flashAt = clearAt = shieldAt = scorePopAt = scoreTintUntil = -10; slotFilledAt[0] = slotFilledAt[1] = -10;
            SetSlot(0, false); SetSlot(1, false);
            Strip.ResetRun();
        }

        // The zoo's rear-view mirror (style guide 6-2): stage 0 hidden, 1 coming in, 2 close, 3 about to bite.
        public void SetRearMirror(Texture texture, int stage)
        {
            mirrorStage = Mathf.Clamp(stage, 0, 3);
            mirrorImage.image = texture;
        }
        int mirrorStage; float mirrorSize;

        public void Render(RunSession session, IHudData hudData, RunHudModel model, float time)
        {
            now = time; data = hudData;
            Root.Layout();
            bool running = session.Flow.State == GameFlowState.Running;
            // Score: changes at once, pops 1.08x for 0.15 s; a big gain tints it for 0.3 s.
            int s = session.Score.Score;
            if (s != shownScore)
            {
                if (shownScore >= 0 && s > shownScore) { scorePopAt = now; if (s - shownScore >= 100) scoreTintUntil = now + .3f; }
                shownScore = s; score.text = UiTokens.Points(s);
            }
            float pop = UiTokens.Pop((now - scorePopAt) / .15f, .08f);
            score.style.scale = new Scale(new Vector3(pop, pop, 1));
            score.style.color = now < scoreTintUntil ? UiTokens.Accent : UiTokens.Text;
            int m = Mathf.FloorToInt(session.Score.Distance);
            if (m != shownMeters) { shownMeters = m; distance.text = UiTokens.N(m) + " m"; }
            int mk = session.Troop.Kept;
            if (mk != shownMonkeys) { shownMonkeys = mk; monkeys.text = UiTokens.N(mk); }

            UpdateWarnings(session);
            UpdateChase(session, running);
            UpdateEdges(session, running);
            UpdateMirror();
            UpdatePose(model);
            UpdateStair(model, running);
            gestureProgress = data?.Pause?.GestureProgress ?? 0;
            UiTokens.Show(gesture, running && gestureProgress > 0);
            if (gestureProgress > 0) gesture.MarkDirtyRepaint();
            UiTokens.Show(lost, running && (model.ShowPoseRecovery || PreviewLost));
            UpdateDistance(running && !model.ShowPoseRecovery && !session.Paused);
            if (lost.style.display == DisplayStyle.Flex) lostPulse.MarkDirtyRepaint();

            // 3, 2, 1: numbers only.
            float banner = data?.StartBanner ?? 0;
            if (running && banner > 0 && !model.ShowPoseRecovery)
            {
                int n = Mathf.CeilToInt(banner);
                countdown.text = n.ToString();
                float f = banner - Mathf.Floor(banner);
                float sc = 1 + .1f * Mathf.Clamp01((f - .8f) / .2f);
                countdown.style.scale = new Scale(new Vector3(sc, sc, 1));
                countdown.style.opacity = Mathf.Clamp01(f * 4 + .2f);
                UiTokens.Show(countdown, true);
            }
            else UiTokens.Show(countdown, false);
            flash.style.opacity = (data?.CaughtFlash ?? 0) * .45f;

            if (running && !session.Paused && data != null && !session.IsTutorial) Strip.Tick(data.Race, data.HazardNear, now);
            Strip.Render(running && data != null && !session.IsTutorial ? data.Race : null, data != null && data.HazardNear, now);
        }

        void UpdateWarnings(RunSession session)
        {
            int w = Mathf.Clamp(WarningCount(session), 0, 2);
            if (w > warnings) { for (int i = warnings; i < w; i++) slotFilledAt[i] = now; flashAt = now; flashColor = session.LastWarning == WarningCause.Spotted ? UiTokens.Alarm : UiTokens.Danger; }
            else if (w < warnings) clearAt = now;
            warnings = w;
            for (int i = 0; i < 2; i++)
            {
                // Leaving the map empties the full slots from the left over 0.4 s.
                bool full = i < w || (now - clearAt < .4f && now - clearAt < .2f * (i + 1) && slotFull[i]);
                if (full != slotFull[i]) SetSlot(i, full);
                // The tutorial's banana lesson: the empty slot blinks its outline (one more is the capture); the slot itself stays put.
                bool next = session.BlinkNextWarning && i == w && w < 2, on = next && Mathf.Repeat(now, .6f) < .3f;
                float b = now - slotFilledAt[i];
                UiTokens.Show(slotRings[i], (b >= 0 && b < .72f && Mathf.Repeat(b, .24f) < .12f) || on);
            }
            int saved = session.ShieldSaves;
            if (saved > shields) shieldAt = now;
            shields = saved;
            UiTokens.Show(shield, now - shieldAt < .6f);
        }

        // Warnings this map (two slots). The v2 warning rules count slips and police catches; the HUD only reads the number.
        public static int WarningCount(RunSession session) => PreviewWarnings ?? session.Warnings;
        // Review captures only (DevTools): show a state the synthetic run cannot reach on its own.
        public static int? PreviewWarnings; public static bool PreviewLost; public static float? PreviewChase; public static DistanceState? PreviewDistance;

        // The distance icon pops in (1.15x, 0.25 s), pulses gently for its first two seconds, then holds still while the
        // player is still too close or too far.
        void UpdateDistance(bool running)
        {
            var state = PreviewDistance ?? (running && data != null ? data.PoseDistance : DistanceState.Ok);
            if (state != distanceShown) { if (state != DistanceState.Ok) distanceAt = now; distanceShown = state; distanceIcon.MarkDirtyRepaint(); }
            bool show = state != DistanceState.Ok;
            UiTokens.Show(distanceIcon, show);
            if (!show) return;
            float t = now - distanceAt;
            float sc = t < .25f ? UiTokens.Pop(t / .25f, .15f) : t < 2.25f ? 1 + .06f * Mathf.Abs(Mathf.Sin((t - .25f) * Mathf.PI * 1.5f)) : 1;
            distanceIcon.style.scale = new Scale(new Vector3(sc, sc, 1));
        }

        void UpdateChase(RunSession session, bool running)
        {
            // The mine's police (pace pressure); the prison guard's gauge once it starts filling. The zoo uses the mirror.
            var kind = session.Section.Kind;
            bool mine = kind == SectionKind.Mine || (kind == SectionKind.Prison && session.ChaserGauge > 0) || PreviewChase.HasValue;
            UiTokens.Show(chase, running && mine);
            if (!running || !mine) return;
            float v = ChaseFraction(session);
            float shown = Mathf.Max(.12f, v);
            chaseFill.style.width = 554 * shown;
            chaseFill.style.backgroundColor = v > .7f ? UiTokens.Danger : UiTokens.Warn;
            chaseCap.style.left = Mathf.Clamp(554 * shown - 40, -8, 470);
        }
        public static float ChaseFraction(RunSession session) => PreviewChase ?? Mathf.Clamp01(session.Section.Kind == SectionKind.Prison ? session.ChaserGauge : Mathf.Max(session.PolicePressure, session.ChaserGauge));

        void UpdateEdges(RunSession session, bool running)
        {
            float a = 0; Color c = flashColor;
            float t = now - flashAt;
            // Warning: three 0.12 s flashes at 55% (never faster than 3 per second).
            if (t >= 0 && t < .72f) a = Mathf.Repeat(t, .24f) < .12f ? .55f : 0;
            else if (running && (ChaseFraction(session) >= .7f || mirrorStage >= 2))
            {
                // The chaser is close: a weak 1 s pulse, at most 24%.
                a = .24f * (.5f + .5f * Mathf.Sin(now * Mathf.PI * 2)); c = UiTokens.Danger;
            }
            for (int i = 0; i < 4; i++) { edges[i].style.opacity = a; edges[i].style.unityBackgroundImageTintColor = c; }
        }

        void UpdateMirror()
        {
            float target = mirrorStage == 0 ? 0 : mirrorStage == 1 ? 280 : mirrorStage == 2 ? 320 : 360;
            float speed = target > mirrorSize ? 360 / .25f : 360 / .4f;
            mirrorSize = Mathf.MoveTowards(mirrorSize, target, speed * Time.unscaledDeltaTime);
            UiTokens.Show(mirror, mirrorSize > 4);
            if (mirrorSize <= 4) return;
            mirror.style.left = 230 - mirrorSize / 2; mirror.style.top = 830 - mirrorSize / 2; mirror.style.width = mirrorSize; mirror.style.height = mirrorSize;
            float border = mirrorStage == 3 ? 18 : mirrorStage == 2 ? 14 : 12;
            Color col = mirrorStage == 3 ? UiTokens.Danger : mirrorStage == 2 ? Color.Lerp(UiTokens.Warn, UiTokens.Danger, .5f) : UiTokens.Warn;
            UiTokens.Border(mirrorRing, border, col);
        }

        void UpdateStair(RunHudModel model, bool running)
        {
            bool show = running && model.ShowStair;
            UiTokens.Show(stair, show);
            if (!show) return;
            kneeGauge = model.KneeGauge; kneeWarning = model.KneeWarning; stairProgress = model.StairProgress;
            float sc = kneeWarning ? 1 + .05f * Mathf.Abs(Mathf.Sin(now * Mathf.PI * 3)) : 1;
            stair.style.scale = new Scale(new Vector3(sc, sc, 1));
            stair.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
            UiTokens.Border(stair, 4, kneeWarning ? UiTokens.Danger : UiTokens.A(UiTokens.PanelEdge, .9f));
            stairDrawing.MarkDirtyRepaint();
        }

        void DrawStair(Painter2D p, Rect r)
        {
            // Knee ring (left): track, then the time left before the next step is late.
            var c = new Vector2(r.x + 60, r.y + r.height / 2);
            Color ringCol = kneeWarning ? UiTokens.Danger : UiTokens.Accent;
            UiIcons.Ring(p, c, 42, 12, UiTokens.A(UiTokens.Deep, .8f));
            if (kneeGauge > .01f) UiIcons.Ring(p, c, 42, 12, ringCol, -90, -90 + 360 * Mathf.Clamp01(kneeGauge));
            // A leg with the knee raised: thigh forward, shin down, a foot; the standing leg straight.
            Color leg = kneeWarning ? UiTokens.Danger : UiTokens.Text;
            var hip = c + new Vector2(-6, -18);
            UiIcons.Line(p, hip, hip + new Vector2(-4, 40), 8, UiTokens.A(UiTokens.Text, .55f));
            var knee = hip + new Vector2(20, 4);
            var ankle = knee + new Vector2(2, 24);
            UiIcons.Line(p, hip, knee, 9, leg); UiIcons.Line(p, knee, ankle, 8, leg); UiIcons.Line(p, ankle, ankle + new Vector2(10, 0), 7, leg);
            UiIcons.Circle(p, knee, 5, leg);

            // Staircase (right): eight steps climbing to the right, lit up to the progress.
            const int steps = 8;
            float x0 = r.x + 124, x1 = r.xMax - 22, yb = r.yMax - 18, yt = r.y + 16;
            float sw = (x1 - x0) / steps, sh = (yb - yt) / steps;
            float lit = Mathf.Clamp01(stairProgress) * steps;
            for (int i = 0; i < steps; i++)
            {
                var box = new Rect(x0 + i * sw + 1, yb - (i + 1) * sh, sw - 2, (i + 1) * sh);
                UiIcons.RoundRect(p, box, 4, UiTokens.A(UiTokens.Deep, .8f));
                float f = Mathf.Clamp01(lit - i);
                if (f > 0)
                {
                    var on = new Rect(box.x, box.y, box.width * f, box.height);
                    UiIcons.RoundRect(p, on, 4, UiTokens.Accent);
                }
            }
            // Where I am on the climb: a dot on the step edge.
            float px = x0 + Mathf.Clamp01(stairProgress) * (x1 - x0);
            float py = yb - Mathf.Min(steps, Mathf.Ceil(Mathf.Max(lit, .01f))) * sh - 10;
            UiIcons.Circle(p, new Vector2(Mathf.Clamp(px, x0 + 10, x1 - 10), py), 9, UiTokens.Text);
        }

        void UpdatePose(RunHudModel model)
        {
            bool recovering = model.ShowPoseRecovery;
            bool show = model.ShowCamera && data != null && data.CameraDetected && (recovering || PosePreview.Live(data));
            UiTokens.Show(poseWindow, show);
            if (!show) return;
            poseImage.image = data.CameraTexture;
            poseImage.tintColor = recovering ? new Color(.35f, .35f, .35f, 1) : Color.white;
            UiTokens.Border(poseWindow, recovering ? 10 : 4, recovering ? UiTokens.Danger : UiTokens.PanelEdge);
            skeleton.MarkDirtyRepaint();
        }

        void DrawSkeleton(Painter2D p, Rect r)
        {
            var frame = data?.PoseFrame;
            if (frame == null || !frame.HasPose || data.PoseStatus != PoseStatus.Tracking) return;
            // Same crop as the image (ScaleAndCrop). Landmarks are already mirror-view (X = 1 - u) like the mirrored image, so X maps directly.
            float aspect = frame.Aspect > 0 ? frame.Aspect : 4f / 3f;
            float w = r.width, h = r.height; float vw = Mathf.Max(w, h * aspect), vh = vw / aspect; if (vh < h) { vh = h; vw = h * aspect; }
            Vector2 P(PoseLandmark l) => new Vector2(r.center.x + (l.X - .5f) * vw, r.center.y + (l.Y - .5f) * vh);
            var bone = new Color(.3f, 1f, .55f);
            for (int b = 0; b < PoseJoint.Bones.GetLength(0); b++)
            {
                var a = frame.Points[PoseJoint.Bones[b, 0]]; var c = frame.Points[PoseJoint.Bones[b, 1]];
                if (a.Visibility < .5f || c.Visibility < .5f) continue;
                UiIcons.Line(p, P(a), P(c), 4, bone);
            }
        }
    }
}
