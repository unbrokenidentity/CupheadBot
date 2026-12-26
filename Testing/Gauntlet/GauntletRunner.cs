using System;
using System.Collections.Generic;
using UnityEngine;

namespace CupheadBot
{
    public static class GauntletRunner
    {
        private enum Phase
        {
            Idle,
            Loading,
            WaitingStart,
            Fighting,
            PostFightWait
        }

        private static GauntletSuite _suite;
        private static readonly List<GauntletFightResult> _results = new List<GauntletFightResult>(48);
        private static readonly GauntletMetricsTracker _tracker = new GauntletMetricsTracker();

        private static Phase _phase = Phase.Idle;
        private static int _currentIndex = 0;
        private static float _phaseElapsedUnscaled = 0f;
        private static float _fightElapsedUnscaled = 0f;
        private static string _pendingStatus = "";
        private static string _runTimestamp = "";
        private static string _runLogsDir = "";
        private static bool _prevRunInBg = false;
        private static bool _diedThisFight = false;
        private static int _prevVSyncCount = 1;
        private static int _prevTargetFrameRate = -1;

        public static bool IsRunning => _phase != Phase.Idle;

        public static string HudStatusText
        {
            get
            {
                if (!IsRunning || _suite == null || _currentIndex >= _suite.Entries.Count)
                    return "";
                var e = _suite.Entries[_currentIndex];
                return string.Format("Gauntlet [{0}/{1}]: {2} ({3}) {4} {5:0.0}s x{6:0.0} [F5:Stop F6:Skip]",
                    _currentIndex + 1, _suite.Entries.Count, e.Level, e.Mode, _phase, _fightElapsedUnscaled, _suite.TimeScale);
            }
        }

        public static void Toggle()
        {
            if (IsRunning)
                Stop("Stopped by user (F5)");
            else
                Start();
        }

        public static void SkipCurrent()
        {
            if (!IsRunning) return;
            FinalizeAndAdvance("SKIP", false);
        }

        public static void Start()
        {
            _suite = GauntletSuite.LoadOrCreateDefault();
            if (_suite.Entries.Count == 0)
            {
                Debug.LogWarning("[CupheadBot] Gauntlet suite is empty: " + GauntletSuite.SuiteFilePath);
                return;
            }

            _results.Clear();
            _currentIndex = 0;
            _runTimestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            _runLogsDir = GauntletReport.CreateRunLogsDirectory(_runTimestamp);
            _prevRunInBg = Application.runInBackground;
            Application.runInBackground = true;
            FlightRecorder.SuppressAutoDump = true;

            _prevVSyncCount = QualitySettings.vSyncCount;
            _prevTargetFrameRate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;

            Debug.Log("[CupheadBot] Starting Gauntlet (" + _suite.Entries.Count + " bosses, TimeScale=" + _suite.TimeScale + "x)");
            BeginCurrentEntry();
        }

        public static void Stop(string reason)
        {
            if (!IsRunning) return;

            if (_tracker.Current != null && (_phase == Phase.Fighting || _phase == Phase.PostFightWait))
            {
                var r = _tracker.Finish("ABORTED", _fightElapsedUnscaled);
                if (r != null) _results.Add(r);
            }

            if (_suite != null)
                GauntletReport.WriteSummary(_runTimestamp, _suite.TimeScale, _suite.Entries.Count, _results, true);

            CleanupState();
            Debug.Log("[CupheadBot] Gauntlet finished (" + reason + "). Report: " + GauntletReport.SummaryFilePath);
        }

        public static void Update()
        {
            if (!IsRunning || _suite == null) return;

            float dtUnscaled = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            _phaseElapsedUnscaled += dtUnscaled;

            GauntletEntry entry = _suite.Entries[_currentIndex];
            Level lvl = Level.Current;

            if (_phase == Phase.Loading)
            {
                Time.timeScale = 1.0f;
                if (_phaseElapsedUnscaled >= 0.6f && lvl != null && lvl.CurrentLevel == entry.Level)
                {
                    _phase = Phase.WaitingStart;
                    _phaseElapsedUnscaled = 0f;
                }
                else if (_phaseElapsedUnscaled >= 22f)
                {
                    FinalizeAndAdvance("LOAD_ERR", false);
                }
                return;
            }

            if (_phase == Phase.WaitingStart)
            {
                Time.timeScale = 1.0f;
                if (lvl == null)
                {
                    if (_phaseElapsedUnscaled >= 22f)
                        FinalizeAndAdvance("LOAD_ERR", false);
                    return;
                }

                if (lvl.Started)
                {
                    _phase = Phase.Fighting;
                    _phaseElapsedUnscaled = 0f;
                    _fightElapsedUnscaled = 0f;
                    _diedThisFight = false;
                    BotInput.Enabled = true;
                }
                else if (_phaseElapsedUnscaled >= 22f)
                {
                    FinalizeAndAdvance("LOAD_ERR", false);
                }
                return;
            }

            if (_phase == Phase.Fighting)
            {
                _fightElapsedUnscaled += dtUnscaled;

                if (lvl == null)
                {
                    string sceneName = SceneLoader.SceneName ?? "";
                    bool wonScene = Level.Won || sceneName.IndexOf("win", StringComparison.OrdinalIgnoreCase) >= 0;
                    _pendingStatus = wonScene ? "PASS" : "FAIL";
                    EnterPostFightWait();
                    return;
                }

                if (_diedThisFight)
                {
                    _pendingStatus = "FAIL";
                    EnterPostFightWait();
                    return;
                }

                if (Level.Won)
                {
                    _pendingStatus = "PASS";
                    EnterPostFightWait();
                    return;
                }

                if (lvl.LevelTime >= entry.TimeoutSec)
                {
                    _pendingStatus = "TIMEOUT";
                    EnterPostFightWait();
                    return;
                }

                // Accelerate only normal running speed without clobbering hitstop/pause (Time.timeScale == 0)
                if (!CupheadTime.IsPaused() && !lvl.Ending && Time.timeScale > 0.95f && Time.timeScale < _suite.TimeScale + 0.05f)
                    Time.timeScale = _suite.TimeScale;

                int desiredFps = Mathf.Clamp(Mathf.RoundToInt(60f * _suite.TimeScale), 60, 240);
                if (Application.targetFrameRate != desiredFps)
                    Application.targetFrameRate = desiredFps;

                return;
            }

            if (_phase == Phase.PostFightWait)
            {
                Time.timeScale = 1.0f;
                if (_phaseElapsedUnscaled >= 0.45f)
                {
                    bool saveLog = (_pendingStatus == "PASS") ? _suite.SavePassBlackBox : _suite.SaveFailBlackBox;
                    FinalizeAndAdvance(_pendingStatus, saveLog);
                }
            }
        }

        public static void OnFixedUpdate(WorldState state)
        {
            if (_phase != Phase.Fighting || state == null) return;

            _tracker.RecordTick(state);

            if (state.InLevel && state.Started && state.PlayerHP <= 0)
                _diedThisFight = true;
        }

        private static void BeginCurrentEntry()
        {
            if (_suite == null || _currentIndex >= _suite.Entries.Count)
            {
                Stop("All entries completed");
                return;
            }

            Time.timeScale = 1.0f;
            BotInput.Enabled = false;
            BotInput.ClearAll();

            GauntletEntry entry = _suite.Entries[_currentIndex];
            _tracker.Begin(_currentIndex, entry);
            _phase = Phase.Loading;
            _phaseElapsedUnscaled = 0f;
            _fightElapsedUnscaled = 0f;
            _diedThisFight = false;

            GauntletSceneHelper.ApplyLoadoutIfSpecified(entry);
            if (!GauntletSceneHelper.LoadLevel(entry.Level, entry.Mode))
                FinalizeAndAdvance("LOAD_ERR", false);
        }

        private static void EnterPostFightWait()
        {
            Time.timeScale = 1.0f;
            BotInput.Enabled = false;
            BotInput.ClearAll();
            _phase = Phase.PostFightWait;
            _phaseElapsedUnscaled = 0f;
            Application.targetFrameRate = _prevTargetFrameRate;
        }

        private static void FinalizeAndAdvance(string status, bool saveBlackBox)
        {
            GauntletFightResult res = _tracker.Finish(status, _fightElapsedUnscaled);
            if (res != null)
            {
                if (saveBlackBox)
                    GauntletReport.SaveFightBlackBox(_runLogsDir, res);
                _results.Add(res);
                GauntletReport.WriteSummary(_runTimestamp, _suite.TimeScale, _suite.Entries.Count, _results, false);
            }

            if (_suite.StopOnFail && (status == "FAIL" || status == "TIMEOUT" || status == "LOAD_ERR"))
            {
                Stop("Stopped on failure (" + status + ")");
                return;
            }

            _currentIndex++;
            BeginCurrentEntry();
        }

        private static void CleanupState()
        {
            _phase = Phase.Idle;
            Time.timeScale = 1.0f;
            Application.targetFrameRate = _prevTargetFrameRate;
            QualitySettings.vSyncCount = _prevVSyncCount;
            Application.runInBackground = _prevRunInBg;
            FlightRecorder.SuppressAutoDump = false;
            BotInput.Enabled = false;
            BotInput.ClearAll();
        }
    }
}