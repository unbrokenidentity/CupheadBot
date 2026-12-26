using System.Collections.Generic;
using UnityEngine;

namespace CupheadBot
{
    public struct TrackedEntity
    {
        public int InstanceId;
        public int RootInstanceId;
        public string Name;
        public Bounds Bounds;
        public Vector2 Velocity;
        public Vector2 Acceleration;

        public bool IsCircle;
        public float CircleRadius;

        public bool IsObb;
        public Vector2 ObbCenter;
        public Vector2 ObbHalfSize;
        public float ObbAngleRad;

        public bool IsOrbiting;
        public Vector2 OrbitRootPos;
        public Vector2 OrbitRootVel;
        public float OrbitRadius;
        public float OrbitAngleRad;
        public float OrbitOmegaRad;

        // Exact projectile kinematics for sine, bouncing, and homing projectiles
        public bool IsSineProjectile;
        public Vector2 SineNormal;
        public float SineAngle;
        public float SineOmega;
        public float SineSize;

        public bool BounceInArena;

        public bool IsHoming;
        public Vector2 HomingDir;
        public float HomingSpeed;
        public float HomingRotSpeed;
        public Vector2 HomingTarget;

        // Generic kinematics overrides set by BossHints (0 = default heuristic, < 0 = uncapped)
        public float MaxVelPredictT;
        public float MaxAccPredictT;
        public bool ClampToArenaX;
        public float ClampPadX;
        public bool ClampPadFromExtents;
        public bool StopAtGroundY;
        public float GroundStopCenterY;
        public float GroundLandedHalfY;
        public float PostLandVelX;
        public float PostLandDelay;
        public float ExpandXSpeed;
        public float ExpandXMax;
        public float ExpandXDelay;

        // Time windows (seconds): 0 from-delay = active immediately; <= 0 until = active forever
        public float ActiveFromDelay;
        public float ActiveUntilTime;

        // Platform lifetime timing (seconds)
        public float PlatformMaxTime;
        public float PlatformDyingAtTime;
        public bool PlatformDying;

        // Smooth root-driven hazard prediction (avoids 24fps collider animation jitter)
        public bool HasSmoothRoot;
        public Vector2 RootSmoothPos;
        public Vector2 RootLocalOffset;

        public bool IsHazard;
        public bool IsParryable;
        public bool IsParrySwitch;
        public bool IsExactProjectile;
        public bool IsUnknownSpawnProj;
        public bool IsTarget;
        public bool IsPlatform;
        public bool CanFallThrough;
        public bool IsSynthetic;
    }

    public class WorldState
    {
        public bool InLevel;
        public bool Started;
        public PlayerMode Mode;

        public float LevelLeft;
        public float LevelRight;
        public float ArenaLeft;
        public float ArenaRight;
        public float ArenaGround;
        public float ArenaCeiling;
        public bool HasSolidFloor;
        public bool FloorIsDangerous;
        public float PitY;

        public Rect CameraBounds;
        public float CameraRotationZ;
        public bool CameraRotates;

        public Vector2 PlayerPos;
        public Bounds PlayerBounds;
        public int PlayerHP;
        public int PlayerMaxHP;
        public float SuperMeter;
        public bool CanTakeDamage;
        public bool IsPostHitInvuln;
        public bool HasSmokeDash;
        public bool HasFloatCharm;
        public bool IsChalice;
        public bool IsChaliceDuckDash;
        public bool ChaliceShieldOn;
        public float FacingDir;
        public bool ChaliceParryCooldown;
        public float ChaliceParryCooldownTimer;
        public bool IsChessBoss;
        public bool ControlsReversed;

        public Weapon CurrentWeapon;
        public Weapon PrimaryWeapon;
        public Weapon SecondaryWeapon;
        public Super EquippedSuper;
        public Charm EquippedCharm;
        public int CurseCharmLevel;

        public bool Grounded;
        public bool Dashing;
        public bool Ducking;
        public bool GravityReversed;
        public bool ChaliceDoubleJumped;
        public float VelYNorm;
        public LevelPlayerMotor.JumpManager.State JumpState;
        public float JumpHoldTimer;
        public float FloatTimer;
        public float TimeInAir;
        public LevelPlayerMotor.DashManager.State DashState;
        public int DashDir;
        public float DashTimer;
        public float TimeSinceGroundDash;

        public bool PlaneShrunk;
        public bool PlaneShrinking;
        public PlanePlayerAnimationController.ShrinkStates PlaneShrinkState;
        public float PlaneShrinkCooldown;
        public bool PlaneWeaponBusy;
        public bool PlaneParrying;
        public PlanePlayerParryController.ParryState PlaneParryState;
        public float PlaneParryCooldown;
        public bool PlaneIsStoned;
        public Weapon PlaneWeapon;
        public bool PlaneCanSwitchToBomb;
        public Vector2 PlaneTargetPos;
        public Vector2 PlaneExternalForce;

        // Extended telemetry fields (zero-alloc enums/ints/bools)
        public LevelPlayerColliderManager.State GroundColliderState;
        public PlanePlayerColliderManager.State PlaneColliderState;
        public LevelPlayerParryController.ParryState GroundParryControllerState;
        public bool ParryAttackUsed;
        public int MotorBufferedInputId; // -1 = none
        public float MotorBufferedTimer;
        public bool MotorAllowInput;
        public LevelPlayerMotor.HitManager.State GroundHitState;
        public float GroundHitTimer;
        public int GroundHitDir;
        public float GroundForceX;
        public float AirForceX;
        public float GroundMoveVelX;
        public bool WeaponIsShooting;
        public bool WeaponExFiring;
        public bool WeaponExAirAble;
        public bool PlaneDamageStun;
        public string BossStateName;
        public string ColliderStateName;
        public string ParryControllerStateName;
        public string BufferedInputName;
        public float BufferTimer;

        public float BossRemainingHP;
        public float BossMaxHP;

        public readonly List<Bounds> Grounds = new List<Bounds>(8);
        public readonly List<TrackedEntity> Hazards = new List<TrackedEntity>(64);
        public readonly List<TrackedEntity> Targets = new List<TrackedEntity>(32);
        public readonly List<TrackedEntity> Parryables = new List<TrackedEntity>(16);
        public readonly List<TrackedEntity> Platforms = new List<TrackedEntity>(16);
        public readonly List<TrackedEntity> AllDebug = new List<TrackedEntity>(128);
    }
}