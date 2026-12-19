using BepInEx;
using System;
using System.IO;
using System.Text;
using UnityEngine;
using static LevelProperties.FlyingMermaid;

namespace CupheadBot
{
    public struct CandidateInfo
    {
        public string Name;
        public float Score;
        public bool AnyHit;
        public int HitTick;
        public float MinDist;
        public bool FallDanger;
        public bool EndOnPlat;
    }

    public static partial class FlightRecorder
    {
        private const int RingSize = 120;
        private const int IncidentTicks = 90; // 75 before hit + 15 after
        private const int MaxIncidents = 4;

        private class FrameSlot
        {
            public bool Valid;
            public int Tick;
            public float LevelTime;
            public PlayerMode Mode;

            public int HP;
            public bool CanTakeDamage;
            public bool Grounded;
            public bool Dashing;
            public bool Ducking;
            public float VelYNorm;
            public LevelPlayerMotor.JumpManager.State JumpState;
            public LevelPlayerMotor.DashManager.State DashState;

            public Vector2 PlayerPos;
            public Vector2 PlayerBoxCenter;
            public float AxisX;
            public float AxisY;
            public bool BtnJump;
            public bool BtnDash;
            public bool BtnLock;
            public bool BtnSuper;

            public bool HasSolidFloor;
            public bool FloorIsDangerous;
            public float PitY;
            public bool AnyGroundSafe;
            public string ChosenAction;

            public readonly CandidateInfo[] Candidates = new CandidateInfo[5];
            public int CandidateCount;

            public readonly TrackedEntity[] Hazards = new TrackedEntity[10];
            public int HazardCount;

            public readonly TrackedEntity[] Platforms = new TrackedEntity[6];
            public int PlatformCount;

            public readonly TrackedEntity[] Parries = new TrackedEntity[3];
            public int ParryCount;
        }

        private class Incident
        {
            public int HitNumber;
            public int HpBefore;
            public int HpAfter;
            public int HitIndexInArray;
            public int Count;
            public int PostTicksRemaining;
            public readonly FrameSlot[] Frames = new FrameSlot[IncidentTicks];

            public Incident()
            {
                for (int i = 0; i < Frames.Length; i++)
                    Frames[i] = new FrameSlot();
            }
        }

        private static readonly FrameSlot[] _ring = new FrameSlot[RingSize];
        private static int _ringHead = 0;
        private static int _tickCounter = 0;
        private static int _prevHp = -1;
        private static bool _wasInLevel = false;

        private static readonly Incident[] _incidents = new Incident[MaxIncidents];
        private static int _incidentCount = 0;
        private static int _activeRecordingIdx = -1;
        private static bool _autoDumpedThisDeath = false;

        static FlightRecorder()
        {
            for (int i = 0; i < RingSize; i++)
                _ring[i] = new FrameSlot();
            for (int i = 0; i < MaxIncidents; i++)
                _incidents[i] = new Incident();
        }

        public static string OutputFilePath => Path.Combine(Paths.BepInExRootPath, "CupheadBot_BlackBox.txt");

        public static void Record(WorldState state, bool jump, bool dash, bool lockAim, bool super)
        {
            if (!state.InLevel || !state.Started)
            {
                if (_wasInLevel)
                {
                    _wasInLevel = false;
                    _prevHp = -1;
                }
                return;
            }

            if (!_wasInLevel)
            {
                _wasInLevel = true;
                _tickCounter = 0;
                _prevHp = state.PlayerHP;
                _incidentCount = 0;
                _activeRecordingIdx = -1;
                _autoDumpedThisDeath = false;
                for (int i = 0; i < RingSize; i++) _ring[i].Valid = false;
            }

            _tickCounter++;
            FrameSlot slot = _ring[_ringHead];
            FillSlot(slot, state, jump, dash, lockAim, super);
            _ringHead = (_ringHead + 1) % RingSize;

            // Append post-hit frames if an incident is still recording
            if (_activeRecordingIdx >= 0)
            {
                Incident inc = _incidents[_activeRecordingIdx];
                if (inc.PostTicksRemaining > 0 && inc.Count < IncidentTicks)
                {
                    CopySlot(slot, inc.Frames[inc.Count]);
                    inc.Count++;
                    inc.PostTicksRemaining--;
                }
                if (inc.PostTicksRemaining == 0)
                    _activeRecordingIdx = -1;
            }

            // Detect HP drop while bot is active
            if (BotInput.Enabled && _prevHp > 0 && state.PlayerHP < _prevHp)
            {
                StartIncident(_prevHp, state.PlayerHP);
            }
            _prevHp = state.PlayerHP;

            // Auto-dump once the player dies so the user never misses the log
            if (BotInput.Enabled && state.PlayerHP <= 0 && !_autoDumpedThisDeath && _activeRecordingIdx < 0)
            {
                _autoDumpedThisDeath = true;
                DumpToFile("Auto-dump on death");
            }
        }

        private static void StartIncident(int hpBefore, int hpAfter)
        {
            if (_incidentCount >= MaxIncidents) return;

            Incident inc = _incidents[_incidentCount];
            inc.HitNumber = _incidentCount + 1;
            inc.HpBefore = hpBefore;
            inc.HpAfter = hpAfter;
            inc.Count = 0;

            int preCount = 75;
            int start = (_ringHead - preCount + RingSize) % RingSize;
            for (int i = 0; i < preCount; i++)
            {
                FrameSlot src = _ring[(start + i) % RingSize];
                if (!src.Valid) continue;
                CopySlot(src, inc.Frames[inc.Count]);
                inc.Count++;
            }

            inc.HitIndexInArray = inc.Count - 1;
            inc.PostTicksRemaining = (hpAfter <= 0) ? 5 : 15;
            _activeRecordingIdx = _incidentCount;
            _incidentCount++;
        }
    }
}
