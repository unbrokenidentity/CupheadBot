using BepInEx;
using System;
using System.IO;
using UnityEngine;

namespace CupheadBot
{
    public struct ScoreBreakdown
    {
        public float SurvivalUtil;
        public float TacticalUtil;
        public float TerminalUtil;
        public float CombatUtil;
        public float ObjectiveUtil;
        public float ResourceCost;
        public float WarmStartBonus;
    }

    public struct CandidateInfo
    {
        public string Name;
        public string PlanSequence;
        public float Score;
        public int SurvivalRank;
        public int ConstraintRank;
        public float Utility;
        public bool AnyHit;
        public int HitTick;
        public string KillHazardName;
        public int KillHazardId;
        public Vector2 SimHitPos;
        public Vector2 SimKillHazPos;
        public float MinDist;
        public bool FallDanger;
        public bool EndOnPlat;
        public int EscapeWays;
        public float TerminalScore;
        public int BestEscapePolicy;
        public ScoreBreakdown Breakdown;
    }

    public struct RootBranchInfo
    {
        public string ActionName;
        public bool Feasible;
        public string PruneReason;
        public int SurvivalRank;
        public int ConstraintRank;
        public float Utility;
        public bool AnyHit;
        public int HitTick;
        public string KillHazardName;
    }

    [Flags]
    public enum AnomalyFlags
    {
        None = 0,
        Trapped = 1 << 0,
        NoSafePath = 1 << 1,
        SimPlayerErr = 1 << 2,
        SimHazErr = 1 << 3,
        ParryFail = 1 << 4,
        FloorFlip = 1 << 5
    }

    public enum IncidentKind
    {
        Damage,
        ShieldBreak,
        PitKnockUp,
        Stoned,
        ControlsReversed
    }

    public struct DamageAuditInfo
    {
        public float Damage;
        public DamageDealer.DamageSource Source;
        public DamageDealer.Direction Direction;
        public Vector2 Origin;
        public float StoneTime;
        public PlayerDamageReceiver.State PreReceiverState;
        public bool PreCanTakeDamage;
        public bool PreSuperInvincible;
        public bool PreChaliceShield;
        public bool PostChaliceShield;
    }

    public struct ColliderAuditEntry
    {
        public int InstanceId;
        public string Name;
        public string LayerName;
        public string Tag;
        public bool Enabled;
        public bool IsTrigger;
        public Bounds Bounds;
        public float DistToPlayerBounds;
        public string Components;
        public string TrackedStatus;
    }

    public struct SimAuditEntry
    {
        public bool Valid;
        public int HorizonTicks;
        public float PlayerDx;
        public float PlayerDy;
        public float PlayerDist;
        public bool PredGrounded;
        public bool PredDashing;
        public float PredVelYNorm;
        public float WorstHazDist;
        public float WorstHazDx;
        public float WorstHazDy;
        public string WorstHazName;
    }

    public static partial class FlightRecorder
    {
        private const int RingSize = 180;
        private const int IncidentTicks = 53; // 45 before + 8 after
        private const int MaxIncidents = 8;

        private const int PredRingSize = 24;
        private const int PredHazardCap = 16;
        private const int SimAuditCount = 4;
        private static readonly int[] PredOffsets = { 0, 2, 5, 9 }; // +1, +3, +6, +10 ticks

        private struct SessionHeader
        {
            public Levels Level;
            public string SceneName;
            public Level.Mode Difficulty;
            public PlayerMode Mode;
            public float LevelTime;
            public bool IsDicePalace;
            public bool IsDicePalaceMain;
            public bool IsChessBoss;
            public bool IsTowerOfPower;
            public bool IsGraveyard;
            public bool CameraRotates;
            public bool RotateControlsWithCamera;
            public float ArenaLeft, ArenaRight, ArenaGround, ArenaCeiling, PitY;
            public Rect CamBounds;
            public float CamRotZ;
            public bool IsChalice;
            public Weapon PrimaryWeapon, SecondaryWeapon;
            public Super EquippedSuper;
            public Charm EquippedCharm;
            public int CurseCharmLevel;
            public bool HasSmokeDash, HasFloatCharm;
            public int MaxHP;
            public string ActiveHintModule;
            public float UnityFixedDelta, CupheadFixedDelta, GlobalSpeed;
            public PauseManager.State PauseState;
        }

        private class PredSnapshot
        {
            public bool Valid;
            public int Tick;
            public PlayerMode Mode;
            public readonly Vector2[] PredPos = new Vector2[SimAuditCount];
            public readonly bool[] PredGrounded = new bool[SimAuditCount];
            public readonly bool[] PredDashing = new bool[SimAuditCount];
            public readonly float[] PredVelYNorm = new float[SimAuditCount];
            public int HazardCount;
            public readonly int[] HazardIds = new int[PredHazardCap];
            public readonly string[] HazardNames = new string[PredHazardCap];
            public readonly float[] HazardX = new float[SimAuditCount * PredHazardCap];
            public readonly float[] HazardY = new float[SimAuditCount * PredHazardCap];
        }

        public static bool LastSimErrValid = false;
        public static float LastSimErrPlayer = 0f;
        public static float LastSimErrWorstHazard = 0f;
        public static string LastSimErrHazardName = "";
        public static bool AutoDumpOnWin = false;
        public static bool SuppressAutoDump = false;
        public static int IncidentCount => _incidentCount;
        public static AnomalyFlags LastAnomalies { get; private set; }

        private class FrameSlot
        {
            public bool Valid;
            public int Tick;
            public int FrameCount;
            public float LevelTime;
            public string StepSource;
            public PlayerMode Mode;

            public int HP;
            public bool CanTakeDamage;
            public bool IsPostHitInvuln;
            public bool Grounded;
            public bool Dashing;
            public bool Ducking;
            public float VelYNorm;
            public LevelPlayerMotor.JumpManager.State JumpState;
            public float JumpHoldTimer;
            public float FloatTimer;
            public float TimeInAir;
            public LevelPlayerMotor.DashManager.State DashState;
            public float DashTimer;
            public float TimeSinceGroundDash;
            public bool ChaliceDoubleJumped;
            public bool IsChaliceDuckDash;
            public bool ChaliceParryCooldown;
            public float ChaliceParryCooldownTimer;
            public bool GravityReversed;
            public bool ControlsReversed;
            public bool ChaliceShieldOn;
            public string ColliderStateName;
            public string ParryControllerState;
            public string BufferedInputName;
            public float BufferTimer;

            public bool MotorAllowInput;
            public LevelPlayerMotor.HitManager.State GroundHitState;
            public float GroundForceX;
            public float AirForceX;
            public bool WeaponExFiring;
            public bool WeaponExAirAble;
            public bool PlaneDamageStun;

            public bool PlaneShrunk;
            public PlanePlayerAnimationController.ShrinkStates PlaneShrinkState;
            public float PlaneShrinkCooldown;
            public bool PlaneWeaponBusy;
            public bool PlaneParrying;
            public PlanePlayerParryController.ParryState PlaneParryState;
            public float PlaneParryCooldown;
            public bool PlaneIsStoned;
            public Vector2 PlaneTargetPos;
            public Vector2 PlaneExternalForce;

            public Weapon ActiveWeapon;
            public int ChargeTicks;
            public float SuperMeter;
            public float BossRemainingHP;
            public float BossMaxHP;

            public Vector2 PlayerPos;
            public Bounds PlayerBounds;
            public float RawAxisX, RawAxisY;
            public float AxisX, AxisY;
            public bool BtnShoot, BtnJump, BtnDash, BtnLock, BtnSuper, BtnSwitch;

            public bool HasSolidFloor;
            public bool FloorIsDangerous;
            public float PitY;
            public bool AnyGroundSafe;
            public string ChosenAction;
            public string WinnerPlan;
            public string BossDebugState;
            public TacticalHints Hints;
            public AnomalyFlags Anomalies;

            public readonly CandidateInfo[] Candidates = new CandidateInfo[5];
            public int CandidateCount;

            public readonly RootBranchInfo[] RootStatuses = new RootBranchInfo[18];
            public int RootStatusCount;

            public readonly TrackedEntity[] Hazards = new TrackedEntity[20];
            public int HazardCount;

            public readonly TrackedEntity[] Platforms = new TrackedEntity[10];
            public readonly bool[] PlatformDying = new bool[10];
            public int PlatformCount;

            public readonly TrackedEntity[] Parries = new TrackedEntity[6];
            public int ParryCount;

            public readonly SimAuditEntry[] SimAudit = new SimAuditEntry[SimAuditCount];
        }

        private class Incident
        {
            public int HitNumber;
            public IncidentKind Kind;
            public int HpBefore;
            public int HpAfter;
            public int TriggerTick;
            public float TriggerTime;
            public bool HasDamageInfo;
            public DamageAuditInfo DamageInfo;
            public string BossDebugStateAtTrigger;
            public readonly ColliderAuditEntry[] RawColliders = new ColliderAuditEntry[32];
            public int RawColliderCount;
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
        private static bool _prevFloorDanger = false;
        private static bool _prevChaliceShield = false;
        private static bool _prevStoned = false;
        private static bool _prevReversed = false;
        private static bool _wasInLevel = false;
        private static bool _hasSessionHeader = false;
        private static SessionHeader _header;
        private static WorldState _lastWorldState;

        private static readonly PredSnapshot[] _predRing = new PredSnapshot[PredRingSize];
        private static int _predHead = 0;

        private static readonly Incident[] _incidents = new Incident[MaxIncidents];
        private static int _incidentCount = 0;
        private static int _activeRecordingIdx = -1;
        private static bool _autoDumpedThisDeath = false;
        private static bool _autoDumpedThisWin = false;
        private static int _lastTriggerTick = -1;
        private static int _lastParryPressTick = -999;
        private static int _lastHookDamageTick = -999;

        private static readonly ColliderAuditEntry[] _liveAuditColliders = new ColliderAuditEntry[32];
        private static int _liveAuditCount = 0;

        static FlightRecorder()
        {
            for (int i = 0; i < RingSize; i++)
                _ring[i] = new FrameSlot();
            for (int i = 0; i < MaxIncidents; i++)
                _incidents[i] = new Incident();
            for (int i = 0; i < PredRingSize; i++)
                _predRing[i] = new PredSnapshot();
        }

        public static string OutputFilePath => Path.Combine(Paths.BepInExRootPath, "CupheadBot_BlackBox.txt");

        public static void Record(
            WorldState state,
            float rawAxisX,
            float rawAxisY,
            bool shoot,
            bool jump,
            bool dash,
            bool lockAim,
            bool super,
            bool switchWeapon,
            string stepSource)
        {
            _lastWorldState = state;

            if (!state.InLevel || !state.Started)
            {
                if (_wasInLevel)
                {
                    if (!SuppressAutoDump && AutoDumpOnWin && BotInput.Enabled && Level.Current != null && Level.Won && !_autoDumpedThisWin)
                    {
                        _autoDumpedThisWin = true;
                        DumpToFile("Auto-dump on win");
                    }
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
                _prevFloorDanger = state.FloorIsDangerous;
                _prevChaliceShield = state.ChaliceShieldOn;
                _prevStoned = state.PlaneIsStoned;
                _prevReversed = state.ControlsReversed;
                _incidentCount = 0;
                _activeRecordingIdx = -1;
                _autoDumpedThisDeath = false;
                _autoDumpedThisWin = false;
                _lastTriggerTick = -1;
                _lastParryPressTick = -999;
                _lastHookDamageTick = -999;
                for (int i = 0; i < RingSize; i++) _ring[i].Valid = false;
                for (int i = 0; i < PredRingSize; i++) _predRing[i].Valid = false;
                _predHead = 0;
                LastSimErrValid = false;
                LastSimErrPlayer = 0f;
                LastSimErrWorstHazard = 0f;
                LastSimErrHazardName = "";
                LastAnomalies = AnomalyFlags.None;
            }

            _tickCounter++;
            UpdateSessionHeader(state);

            FrameSlot slot = _ring[_ringHead];
            FillSlot(slot, state, rawAxisX, rawAxisY, shoot, jump, dash, lockAim, super, switchWeapon, stepSource);
            LastAnomalies = slot.Anomalies;
            _ringHead = (_ringHead + 1) % RingSize;

            if (jump && state.Parryables.Count > 0)
                _lastParryPressTick = _tickCounter;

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

            if (BotInput.Enabled)
            {
                if (_prevHp > 0 && state.PlayerHP < _prevHp && _lastTriggerTick != _tickCounter)
                {
                    StartIncident(IncidentKind.Damage, _prevHp, state.PlayerHP, false, default(DamageAuditInfo));
                }
                else if (_prevChaliceShield && !state.ChaliceShieldOn && _lastTriggerTick != _tickCounter)
                {
                    StartIncident(IncidentKind.ShieldBreak, _prevHp, state.PlayerHP, false, default(DamageAuditInfo));
                }
                else if (!_prevStoned && state.PlaneIsStoned && _lastTriggerTick != _tickCounter)
                {
                    StartIncident(IncidentKind.Stoned, _prevHp, state.PlayerHP, false, default(DamageAuditInfo));
                }
                else if (!_prevReversed && state.ControlsReversed && _lastTriggerTick != _tickCounter)
                {
                    StartIncident(IncidentKind.ControlsReversed, _prevHp, state.PlayerHP, false, default(DamageAuditInfo));
                }
            }

            _prevHp = state.PlayerHP;
            _prevFloorDanger = state.FloorIsDangerous;
            _prevChaliceShield = state.ChaliceShieldOn;
            _prevStoned = state.PlaneIsStoned;
            _prevReversed = state.ControlsReversed;

            if (!SuppressAutoDump && BotInput.Enabled && state.PlayerHP <= 0 && !_autoDumpedThisDeath && _activeRecordingIdx < 0)
            {
                _autoDumpedThisDeath = true;
                DumpToFile("Auto-dump on death");
            }
        }

        private static void StartIncident(
            IncidentKind kind, int hpBefore, int hpAfter, bool hasDamageInfo, DamageAuditInfo damageInfo)
        {
            _lastTriggerTick = _tickCounter;

            // Hook already recorded this damage; sync prev-state so the next Record tick
            // does not emit a duplicate incident for the same hit.
            if (hasDamageInfo)
            {
                if (kind == IncidentKind.Damage)
                {
                    _prevHp = hpAfter;
                    _lastHookDamageTick = _tickCounter;
                }
                else if (kind == IncidentKind.ShieldBreak)
                {
                    _prevChaliceShield = damageInfo.PostChaliceShield;
                }
            }

            // If TakeDamage fired mid-tick right before Record or vice-versa, merge damage metadata into same-tick incident
            if (_activeRecordingIdx >= 0 && _incidents[_activeRecordingIdx].TriggerTick == _tickCounter)
            {
                Incident cur = _incidents[_activeRecordingIdx];
                cur.Kind = kind;
                cur.HpAfter = hpAfter;
                if (hasDamageInfo)
                {
                    cur.HasDamageInfo = true;
                    cur.DamageInfo = damageInfo;
                }
                return;
            }

            if (_incidentCount >= MaxIncidents) return;

            Incident inc = _incidents[_incidentCount];
            inc.HitNumber = _incidentCount + 1;
            inc.Kind = kind;
            inc.HpBefore = hpBefore;
            inc.HpAfter = hpAfter;
            inc.TriggerTick = _tickCounter;
            inc.TriggerTime = (Level.Current != null) ? Level.Current.LevelTime : 0f;
            inc.HasDamageInfo = hasDamageInfo;
            inc.DamageInfo = damageInfo;
            inc.BossDebugStateAtTrigger = (_lastWorldState != null) ? BossHints.GetDebugState(_lastWorldState) : "";
            inc.RawColliderCount = CaptureRawColliderAudit(_lastWorldState, inc.RawColliders);
            inc.Count = 0;

            int preCount = 45;
            int start = (_ringHead - preCount + RingSize) % RingSize;
            for (int i = 0; i < preCount; i++)
            {
                FrameSlot src = _ring[(start + i) % RingSize];
                if (!src.Valid) continue;
                CopySlot(src, inc.Frames[inc.Count]);
                inc.Count++;
            }

            inc.HitIndexInArray = Mathf.Max(0, inc.Count - 1);
            inc.PostTicksRemaining = (hpAfter <= 0) ? 4 : 8;
            _activeRecordingIdx = _incidentCount;
            _incidentCount++;
        }
    }
}