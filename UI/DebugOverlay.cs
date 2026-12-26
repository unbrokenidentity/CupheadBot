using System.Text;
using UnityEngine;

namespace CupheadBot
{
    public static class DebugOverlay
    {
        public static bool Enabled = true;
        public static bool ShowHud = true;

        private static int _lastF4Frame = -1;
        private static Texture2D _whiteTex;
        private static GUIStyle _textStyle;
        private static readonly StringBuilder _inputSb = new StringBuilder(64);

        private static readonly Color ColBg = new Color(0f, 0f, 0f, 0.58f);
        private static readonly Color ColText = new Color(0.92f, 0.94f, 0.96f, 1f);
        private static readonly Color ColMuted = new Color(0.68f, 0.72f, 0.78f, 1f);
        private static readonly Color ColSafe = new Color(0.25f, 0.95f, 0.55f, 1f);
        private static readonly Color ColDanger = new Color(1f, 0.28f, 0.28f, 1f);
        private static readonly Color ColWarn = new Color(1f, 0.78f, 0.2f, 1f);
        private static readonly Color ColAltHit = new Color(1f, 0.25f, 0.2f, 0.34f);
        private static readonly Color ColAltSafe = new Color(0.55f, 0.85f, 1f, 0.28f);
        private static readonly Color ColWinPath = new Color(1f, 0.92f, 0.2f, 0.95f);
        private static readonly Color ColAvoidZone = new Color(1f, 0.18f, 0.18f, 0.16f);
        private static readonly Color ColAvoidEdge = new Color(1f, 0.25f, 0.25f, 0.55f);

        private static void EnsureResources()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1);
                _whiteTex.hideFlags = HideFlags.HideAndDontSave;
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }

            if (_textStyle == null && GUI.skin != null)
            {
                _textStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    wordWrap = false,
                    padding = new RectOffset(0, 0, 0, 0)
                };
            }
        }

        public static void Draw(WorldState state)
        {
            if (Input.GetKeyDown(KeyCode.F4) && _lastF4Frame != Time.frameCount)
            {
                _lastF4Frame = Time.frameCount;
                ShowHud = !ShowHud;
            }

            if (!Enabled || Event.current == null || Event.current.type != EventType.Repaint)
                return;

            EnsureResources();

            Camera cam = null;
            if (state.InLevel)
            {
                cam = Camera.main;
                if (cam == null && CupheadLevelCamera.Current != null)
                    cam = CupheadLevelCamera.Current.GetComponent<Camera>();
            }

            if (state.InLevel && cam != null)
                DrawWorldVisuals(state, cam);

            if (ShowHud)
                DrawHud(state);
        }

        private static void DrawWorldVisuals(WorldState state, Camera cam)
        {
            DrawTacticalHints(state, cam);

            if (BotInput.Enabled && !state.IsChessBoss && state.Targets.Count > 0)
            {
                Vector2 targetCenter = GroundScorer.FindNearestTarget(state).Bounds.center;
                DrawWorldLine(cam, state.PlayerBounds.center, targetCenter, new Color(0.2f, 0.95f, 1f, 0.30f), 1.5f);
            }

            for (int i = 0; i < state.AllDebug.Count; i++)
            {
                var e = state.AllDebug[i];
                if (e.IsPlatform)
                    DrawWorldBox(cam, e.Bounds, new Color(1f, 1f, 1f, 0.75f), 2f);
                if (e.IsTarget)
                    DrawWorldBox(cam, e.Bounds, new Color(0.15f, 0.9f, 1f, 0.85f), 2f);
                if (e.IsHazard)
                {
                    if (e.IsSynthetic && e.ActiveFromDelay > 0f)
                        DrawDashedEntityShape(cam, in e, new Color(1f, 0.9f, 0.2f, 0.45f), 1.5f);
                    else
                    {
                        Color hazCol = e.IsSynthetic ? new Color(1f, 0.65f, 0.1f, 0.9f) : new Color(1f, 0.22f, 0.22f, 0.9f);
                        DrawEntityShape(cam, in e, hazCol, 2f);
                    }
                }
                if (e.IsParryable)
                {
                    Color parryCol = new Color(1f, 0.25f, 0.9f, 0.95f);
                    DrawEntityShape(cam, in e, parryCol, e.IsParrySwitch ? 3f : 2f);
                    if (e.IsParrySwitch)
                        DrawDiamond(cam, e.Bounds.center, 11f, parryCol, 2f);
                }
            }

            Color playerCol = !state.CanTakeDamage ? ColWarn : ColSafe;
            DrawWorldBox(cam, state.PlayerBounds, playerCol, 2.5f);

            if (BotInput.Enabled)
            {
                bool isPlane = state.Mode == PlayerMode.Plane;
                Vector2 offset = isPlane ? new Vector2(-10f, 20f) : new Vector2(0f, 50f);

                Vector2[][] altPaths = isPlane ? PlaneBrain.AltPaths : GroundBrain.AltPaths;
                bool[] altHits = isPlane ? PlaneBrain.AltPathHits : GroundBrain.AltPathHits;
                int altCount = isPlane ? PlaneBrain.AltPathCount : GroundBrain.AltPathCount;

                for (int k = 0; k < altCount; k++)
                {
                    Color altCol = altHits[k] ? ColAltHit : ColAltSafe;
                    DrawTrajectory(cam, altPaths[k], offset, altCol, 1.5f, false);
                }

                Vector2[] winPath = isPlane ? PlaneBrain.PredictedPath : GroundBrain.PredictedPath;
                DrawTrajectory(cam, winPath, offset, ColWinPath, 3f, true);
            }
        }

        private static void DrawTacticalHints(WorldState state, Camera cam)
        {
            if (!BotInput.Enabled) return;

            float topY = state.ArenaCeiling + 40f;
            float botY = state.ArenaGround - 40f;
            if (state.PitY > -90000f && state.PitY < botY) botY = state.PitY;

            int colCount = BossHints.Current.AvoidColumnCount;
            for (int i = 0; i < colCount; i++)
            {
                if (!BossHints.Current.GetAvoidColumn(i, out float ax, out float ahw)) continue;
                Bounds zone = new Bounds(new Vector3(ax, (topY + botY) * 0.5f, 0f), new Vector3(ahw * 2f, Mathf.Abs(topY - botY), 0f));
                DrawWorldFilledRect(cam, zone, ColAvoidZone);
                DrawWorldLine(cam, new Vector2(ax - ahw, botY), new Vector2(ax - ahw, topY), ColAvoidEdge, 1.5f);
                DrawWorldLine(cam, new Vector2(ax + ahw, botY), new Vector2(ax + ahw, topY), ColAvoidEdge, 1.5f);
            }

            int planeYCount = BossHints.Current.AvoidPlaneYCount;
            for (int i = 0; i < planeYCount; i++)
            {
                if (!BossHints.Current.GetAvoidPlaneY(i, out float ay, out float ahh)) continue;
                Bounds zone = new Bounds(new Vector3((state.ArenaLeft + state.ArenaRight) * 0.5f, ay, 0f),
                    new Vector3(state.ArenaRight - state.ArenaLeft, ahh * 2f, 0f));
                DrawWorldFilledRect(cam, zone, ColAvoidZone);
                DrawWorldLine(cam, new Vector2(state.ArenaLeft, ay - ahh), new Vector2(state.ArenaRight, ay - ahh), ColAvoidEdge, 1.5f);
                DrawWorldLine(cam, new Vector2(state.ArenaLeft, ay + ahh), new Vector2(state.ArenaRight, ay + ahh), ColAvoidEdge, 1.5f);
            }

            if (BossHints.Current.HasSafeBounds)
            {
                Color boundCol = new Color(1f, 0.55f, 0.1f, 0.65f);
                DrawWorldLine(cam, new Vector2(BossHints.Current.SafeLeft, botY), new Vector2(BossHints.Current.SafeLeft, topY), boundCol, 2f);
                DrawWorldLine(cam, new Vector2(BossHints.Current.SafeRight, botY), new Vector2(BossHints.Current.SafeRight, topY), boundCol, 2f);
            }

            if (BossHints.Current.HasPreferredX)
            {
                float px = BossHints.Current.PreferredX;
                float py = state.FloorIsDangerous ? state.PlayerPos.y : state.ArenaGround;
                DrawWorldLine(cam, new Vector2(px - 10f, py), new Vector2(px + 10f, py), new Color(0.3f, 0.85f, 1f, 0.7f), 2f);
                DrawWorldLine(cam, new Vector2(px, py - 10f), new Vector2(px, py + 10f), new Color(0.3f, 0.85f, 1f, 0.7f), 2f);
            }

            if (BossHints.Current.HasJumpTarget || BossHints.Current.HasPendingParrySwitch)
            {
                Vector2 targetPos = BossHints.Current.HasJumpTarget
                    ? BossHints.Current.JumpTargetPos
                    : BossHints.Current.PendingParrySwitchPos;
                Color targetCol = new Color(1f, 0.4f, 0.95f, 0.9f);
                DrawWorldLine(cam, state.PlayerBounds.center, targetPos, new Color(1f, 0.4f, 0.95f, 0.35f), 1.5f);
                DrawDiamond(cam, targetPos, 14f, targetCol, 2f);
            }
        }

        private static void DrawHud(WorldState state)
        {
            if (_textStyle == null) return;

            bool isPlane = state.Mode == PlayerMode.Plane;
            string action = isPlane ? PlaneBrain.LastAction : GroundBrain.LastAction;
            float score = isPlane ? PlaneBrain.LastScore : GroundBrain.LastScore;

            CandidateInfo[] cands = isPlane ? PlaneBrain.LastCandidates : GroundBrain.LastCandidates;
            int candCount = isPlane ? PlaneBrain.LastCandidateCount : GroundBrain.LastCandidateCount;

            int lines = 5;
            if (GauntletRunner.IsRunning) lines += 1;
            if (BotInput.Enabled)
            {
                lines += 2;
                if (candCount > 0) lines += 1 + candCount;
            }

            const float x = 10f;
            const float y = 10f;
            const float width = 350f;
            const float lineH = 17f;
            float height = 12f + lines * lineH;

            GUI.color = ColBg;
            GUI.DrawTexture(new Rect(x, y, width, height), _whiteTex);
            GUI.color = Color.white;

            float cy = y + 6f;

            DrawLine(x + 8f, cy, width - 16f,
                string.Format("Bot: {0}  |  {1}  [F1:AI F2:All F3:Log F4:HUD]", BotInput.Enabled ? "ON" : "OFF", state.Mode),
                BotInput.Enabled ? ColText : ColMuted);
            cy += lineH;

            if (GauntletRunner.IsRunning)
            {
                DrawLine(x + 8f, cy, width - 16f, GauntletRunner.HudStatusText, ColWarn);
                cy += lineH;
            }

            DrawLine(x + 8f, cy, width - 16f,
                string.Format("Action: {0} ({1:0})", action, score),
                ColText);
            cy += lineH;

            DrawLine(x + 8f, cy, width - 16f,
                string.Format("HP: {0}/{1}   Super: {2:0}%   Boss: {3:0}/{4:0}",
                    state.PlayerHP, state.PlayerMaxHP, state.SuperMeter, state.BossRemainingHP, state.BossMaxHP),
                ColText);
            cy += lineH;

            DrawLine(x + 8f, cy, width - 16f,
                string.Format("Haz: {0}  Tgt: {1}  Pry: {2}  Floor: {3}",
                    state.Hazards.Count, state.Targets.Count, state.Parryables.Count, state.FloorIsDangerous ? "DANGER" : "SAFE"),
                ColMuted);
            cy += lineH;

            DrawLine(x + 8f, cy, width - 16f,
                string.Format("CPU: scan={0:0.0}ms plan={1:0.0}ms (tot={2:0.0}ms)",
                    Plugin.LastScanMs, Plugin.LastPlanMs, Plugin.LastTotalMs),
                ColMuted);
            cy += lineH;

            if (BotInput.Enabled)
            {
                DrawLine(x + 8f, cy, width - 16f, BuildInputText(isPlane), ColMuted);
                cy += lineH;

                string simErrLine = FlightRecorder.LastSimErrValid
                    ? string.Format("SimErr10: P={0:0.0}px H={1:0.0}px ({2})",
                        FlightRecorder.LastSimErrPlayer, FlightRecorder.LastSimErrWorstHazard,
                        string.IsNullOrEmpty(FlightRecorder.LastSimErrHazardName) ? "none" : FlightRecorder.LastSimErrHazardName)
                    : "SimErr10: --";
                DrawLine(x + 8f, cy, width - 16f, simErrLine, ColMuted);
                cy += lineH;

                if (candCount > 0)
                {
                    cy += 4f;
                    DrawLine(x + 8f, cy, width - 16f, "Branches:", ColMuted);
                    cy += lineH - 4f;

                    for (int i = 0; i < candCount; i++)
                    {
                        var c = cands[i];
                        string tag = c.AnyHit
                            ? string.Format("HIT@{0}", c.HitTick)
                            : (c.FallDanger ? "PIT" : string.Format("d={0:0}", c.MinDist));

                        Color col = (i == 0) ? ColText : ColMuted;
                        DrawLine(x + 8f, cy, width - 16f,
                            string.Format("{0}{1,-14} {2,7:0}  {3}", (i == 0) ? "> " : "  ", c.Name, c.Score, tag),
                            col);
                        cy += lineH;
                    }
                }
            }

            GUI.contentColor = Color.white;
            GUI.color = Color.white;
        }

        private static string BuildInputText(bool isPlane)
        {
            _inputSb.Length = 0;
            _inputSb.AppendFormat("In: X={0:0.0} Y={1:0.0}", BotInput.AxisX, BotInput.AxisY);

            bool jump = isPlane ? PlaneBrain.LastParryOut : GroundBrain.LastJumpOut;
            bool dash = isPlane ? PlaneBrain.LastShrinkOut : GroundBrain.LastDashOut;
            bool lockAim = !isPlane && GroundBrain.LastLockOut;
            bool super = isPlane ? PlaneBrain.LastSuperOut : GroundBrain.LastSuperOut;

            if (jump) _inputSb.Append(isPlane ? "  PARRY" : "  JUMP");
            if (dash) _inputSb.Append(isPlane ? "  SHRINK" : "  DASH");
            if (lockAim) _inputSb.Append("  LOCK");
            if (super) _inputSb.Append("  SUP");

            return _inputSb.ToString();
        }

        private static void DrawLine(float x, float y, float w, string text, Color color)
        {
            GUI.contentColor = color;
            GUI.Label(new Rect(x, y, w, 18f), text, _textStyle);
        }

        private static void DrawTrajectory(Camera cam, Vector2[] path, Vector2 offset, Color color, float thickness, bool markEnd)
        {
            if (path == null || path.Length < 2) return;

            Vector2 prev = path[0] + offset;
            for (int i = 2; i < path.Length; i += 2)
            {
                Vector2 cur = path[i] + offset;
                DrawWorldLine(cam, prev, cur, color, thickness);
                prev = cur;
            }

            Vector2 end = path[path.Length - 1] + offset;
            DrawWorldLine(cam, prev, end, color, thickness);
            if (markEnd)
                DrawDiamond(cam, end, 7f, color, 2f);
        }

        private static void DrawEntityShape(Camera cam, in TrackedEntity e, Color color, float thickness)
        {
            if (e.IsCircle && e.CircleRadius > 0.5f)
            {
                DrawWorldCircle(cam, e.Bounds.center, e.CircleRadius, color, thickness);
                return;
            }

            if (e.IsObb)
            {
                DrawWorldOBB(cam, e.ObbCenter, e.ObbHalfSize, e.ObbAngleRad, color, thickness);
                return;
            }

            DrawWorldBox(cam, e.Bounds, color, thickness);
        }

        private static void DrawDashedEntityShape(Camera cam, in TrackedEntity e, Color color, float thickness)
        {
            if (e.IsCircle && e.CircleRadius > 0.5f)
            {
                DrawDashedWorldCircle(cam, e.Bounds.center, e.CircleRadius, color, thickness);
                return;
            }

            if (e.IsObb)
            {
                DrawDashedWorldOBB(cam, e.ObbCenter, e.ObbHalfSize, e.ObbAngleRad, color, thickness);
                return;
            }

            Vector3 min = e.Bounds.min;
            Vector3 max = e.Bounds.max;
            Vector2 bl = new Vector2(min.x, min.y);
            Vector2 br = new Vector2(max.x, min.y);
            Vector2 tr = new Vector2(max.x, max.y);
            Vector2 tl = new Vector2(min.x, max.y);
            DrawDashedWorldLine(cam, bl, br, color, thickness);
            DrawDashedWorldLine(cam, br, tr, color, thickness);
            DrawDashedWorldLine(cam, tr, tl, color, thickness);
            DrawDashedWorldLine(cam, tl, bl, color, thickness);
        }

        private static void DrawDashedWorldOBB(Camera cam, Vector2 center, Vector2 half, float angleRad, Color color, float thickness)
        {
            float cos = Mathf.Cos(angleRad);
            float sin = Mathf.Sin(angleRad);
            Vector2 ax = new Vector2(cos * half.x, sin * half.x);
            Vector2 ay = new Vector2(-sin * half.y, cos * half.y);

            Vector2 c0 = center - ax - ay;
            Vector2 c1 = center + ax - ay;
            Vector2 c2 = center + ax + ay;
            Vector2 c3 = center - ax + ay;

            DrawDashedWorldLine(cam, c0, c1, color, thickness);
            DrawDashedWorldLine(cam, c1, c2, color, thickness);
            DrawDashedWorldLine(cam, c2, c3, color, thickness);
            DrawDashedWorldLine(cam, c3, c0, color, thickness);
        }

        private static void DrawDashedWorldCircle(Camera cam, Vector2 center, float radius, Color color, float thickness)
        {
            const int Segments = 12;
            const float Step = 6.2831855f / Segments;
            Vector2 prev = center + new Vector2(radius, 0f);
            for (int i = 1; i <= Segments; i++)
            {
                float a = i * Step;
                Vector2 cur = center + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
                DrawDashedWorldLine(cam, prev, cur, color, thickness);
                prev = cur;
            }
        }

        private static void DrawDashedWorldLine(Camera cam, Vector2 worldA, Vector2 worldB, Color color, float thickness)
        {
            Vector2 delta = worldB - worldA;
            float total = delta.magnitude;
            if (total < 0.5f) return;

            const float DashLen = 9f;
            const float GapLen = 6f;
            float step = DashLen + GapLen;
            int count = Mathf.Max(1, Mathf.CeilToInt(total / step));
            Vector2 dir = delta / total;
            for (int i = 0; i < count; i++)
            {
                float d0 = i * step;
                float d1 = Mathf.Min(total, d0 + DashLen);
                if (d0 >= total) break;
                DrawWorldLine(cam, worldA + dir * d0, worldA + dir * d1, color, thickness);
            }
        }

        private static void DrawWorldOBB(Camera cam, Vector2 center, Vector2 half, float angleRad, Color color, float thickness)
        {
            float cos = Mathf.Cos(angleRad);
            float sin = Mathf.Sin(angleRad);
            Vector2 ax = new Vector2(cos * half.x, sin * half.x);
            Vector2 ay = new Vector2(-sin * half.y, cos * half.y);

            Vector2 c0 = center - ax - ay;
            Vector2 c1 = center + ax - ay;
            Vector2 c2 = center + ax + ay;
            Vector2 c3 = center - ax + ay;

            DrawWorldLine(cam, c0, c1, color, thickness);
            DrawWorldLine(cam, c1, c2, color, thickness);
            DrawWorldLine(cam, c2, c3, color, thickness);
            DrawWorldLine(cam, c3, c0, color, thickness);
        }

        private static void DrawWorldCircle(Camera cam, Vector2 center, float radius, Color color, float thickness)
        {
            const int Segments = 12;
            const float Step = 6.2831855f / Segments;
            Vector2 prev = center + new Vector2(radius, 0f);
            for (int i = 1; i <= Segments; i++)
            {
                float a = i * Step;
                Vector2 cur = center + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
                DrawWorldLine(cam, prev, cur, color, thickness);
                prev = cur;
            }
        }

        private static void DrawDiamond(Camera cam, Vector2 center, float size, Color color, float thickness)
        {
            Vector2 top = center + new Vector2(0f, size);
            Vector2 right = center + new Vector2(size, 0f);
            Vector2 bot = center + new Vector2(0f, -size);
            Vector2 left = center + new Vector2(-size, 0f);

            DrawWorldLine(cam, top, right, color, thickness);
            DrawWorldLine(cam, right, bot, color, thickness);
            DrawWorldLine(cam, bot, left, color, thickness);
            DrawWorldLine(cam, left, top, color, thickness);
        }

        private static void DrawWorldFilledRect(Camera cam, Bounds bounds, Color color)
        {
            Vector3 min = cam.WorldToScreenPoint(bounds.min);
            Vector3 max = cam.WorldToScreenPoint(bounds.max);
            float x = Mathf.Min(min.x, max.x);
            float w = Mathf.Abs(max.x - min.x);
            float yTop = Screen.height - Mathf.Max(min.y, max.y);
            float h = Mathf.Abs(max.y - min.y);
            if (w < 1f || h < 1f) return;

            GUI.color = color;
            GUI.DrawTexture(new Rect(x, yTop, w, h), _whiteTex);
            GUI.color = Color.white;
        }

        private static void DrawWorldLine(Camera cam, Vector2 worldA, Vector2 worldB, Color color, float thickness)
        {
            Vector3 sa = cam.WorldToScreenPoint(worldA);
            Vector3 sb = cam.WorldToScreenPoint(worldB);
            if (sa.z < 0f || sb.z < 0f) return;

            Vector2 pa = new Vector2(sa.x, Screen.height - sa.y);
            Vector2 pb = new Vector2(sb.x, Screen.height - sb.y);
            Vector2 delta = pb - pa;
            float len = delta.magnitude;
            if (len < 1f) return;

            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, pa);
            GUI.color = color;
            GUI.DrawTexture(new Rect(pa.x, pa.y - thickness * 0.5f, len, thickness), _whiteTex);
            GUI.matrix = prevMatrix;
            GUI.color = Color.white;
        }

        private static void DrawWorldBox(Camera cam, Bounds bounds, Color color, float thickness)
        {
            if (bounds.size.x <= 0.01f || bounds.size.y <= 0.01f) return;

            Vector3 min = cam.WorldToScreenPoint(bounds.min);
            Vector3 max = cam.WorldToScreenPoint(bounds.max);

            float x = Mathf.Min(min.x, max.x);
            float w = Mathf.Abs(max.x - min.x);
            float yTop = Screen.height - Mathf.Max(min.y, max.y);
            float h = Mathf.Abs(max.y - min.y);

            if (w < 2f || h < 2f) return;
            DrawRectBorder(new Rect(x, yTop, w, h), color, thickness);
        }

        private static void DrawRectBorder(Rect r, Color color, float thickness)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, thickness), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.y + r.height - thickness, r.width, thickness), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.y, thickness, r.height), _whiteTex);
            GUI.DrawTexture(new Rect(r.x + r.width - thickness, r.y, thickness, r.height), _whiteTex);
            GUI.color = Color.white;
        }
    }
}