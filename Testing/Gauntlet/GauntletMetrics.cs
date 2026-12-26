using UnityEngine;

namespace CupheadBot
{
    internal sealed class GauntletFightResult
    {
        public int Index;
        public Levels Level;
        public global::Level.Mode Mode;
        public string Status; // PASS, FAIL, TIMEOUT, SKIP, LOAD_ERR
        public float LevelTime;
        public float WallTimeSec;
        public int StartHP;
        public int EndHP;
        public int MaxHP;
        public float BossRemainingHP;
        public float BossMaxHP;
        public int HitsTaken;
        public int IncidentsRecorded;

        public int TotalTicks;
        public int SimSamples;
        public float SumSimPlayerErr;
        public float MaxSimPlayerErr;
        public float SumSimHazErr;
        public float MaxSimHazErr;
        public string WorstSimHazName;

        public int TrappedTicks;
        public int NoSafePathTicks;
        public int SimPlayerErrTicks;
        public int SimHazErrTicks;
        public int ParryFailTicks;

        public string BlackBoxPath;

        public float AvgSimPlayerErr => SimSamples > 0 ? SumSimPlayerErr / SimSamples : 0f;
        public float AvgSimHazErr => SimSamples > 0 ? SumSimHazErr / SimSamples : 0f;
        public float BossHpLeftPct => BossMaxHP > 0.1f ? Mathf.Clamp01(BossRemainingHP / BossMaxHP) * 100f : 0f;
    }

    internal sealed class GauntletMetricsTracker
    {
        private GauntletFightResult _cur;
        private int _prevHp;
        private bool _prevShield;
        private bool _hpInitialized;

        public void Begin(int index, GauntletEntry entry)
        {
            _cur = new GauntletFightResult
            {
                Index = index,
                Level = entry.Level,
                Mode = entry.Mode,
                Status = "RUNNING",
                WorstSimHazName = ""
            };
            _hpInitialized = false;
            _prevHp = 0;
            _prevShield = false;
        }

        public void RecordTick(WorldState state)
        {
            if (_cur == null || state == null || !state.InLevel || !state.Started)
                return;

            _cur.TotalTicks++;
            if (Level.Current != null)
                _cur.LevelTime = Level.Current.LevelTime;

            if (!_hpInitialized)
            {
                _hpInitialized = true;
                _cur.StartHP = state.PlayerHP;
                _cur.MaxHP = state.PlayerMaxHP;
                _prevHp = state.PlayerHP;
                _prevShield = state.ChaliceShieldOn;
            }

            if (state.PlayerHP < _prevHp)
                _cur.HitsTaken += (_prevHp - state.PlayerHP);
            else if (_prevShield && !state.ChaliceShieldOn)
                _cur.HitsTaken++;

            _prevHp = state.PlayerHP;
            _prevShield = state.ChaliceShieldOn;

            _cur.EndHP = state.PlayerHP;
            if (state.BossMaxHP > 0f)
            {
                _cur.BossMaxHP = state.BossMaxHP;
                _cur.BossRemainingHP = state.BossRemainingHP;
            }

            _cur.IncidentsRecorded = FlightRecorder.IncidentCount;

            if (FlightRecorder.LastSimErrValid)
            {
                _cur.SimSamples++;
                float pErr = FlightRecorder.LastSimErrPlayer;
                float hErr = FlightRecorder.LastSimErrWorstHazard;

                _cur.SumSimPlayerErr += pErr;
                if (pErr > _cur.MaxSimPlayerErr) _cur.MaxSimPlayerErr = pErr;

                _cur.SumSimHazErr += hErr;
                if (hErr > _cur.MaxSimHazErr)
                {
                    _cur.MaxSimHazErr = hErr;
                    _cur.WorstSimHazName = FlightRecorder.LastSimErrHazardName ?? "";
                }
            }

            AnomalyFlags anom = FlightRecorder.LastAnomalies;
            if ((anom & AnomalyFlags.Trapped) != 0) _cur.TrappedTicks++;
            if ((anom & AnomalyFlags.NoSafePath) != 0) _cur.NoSafePathTicks++;
            if ((anom & AnomalyFlags.SimPlayerErr) != 0) _cur.SimPlayerErrTicks++;
            if ((anom & AnomalyFlags.SimHazErr) != 0) _cur.SimHazErrTicks++;
            if ((anom & AnomalyFlags.ParryFail) != 0) _cur.ParryFailTicks++;
        }

        public GauntletFightResult Finish(string status, float wallTimeSec)
        {
            if (_cur == null) return null;
            _cur.Status = status;
            _cur.WallTimeSec = wallTimeSec;
            if (status == "PASS")
                _cur.BossRemainingHP = 0f;
            return _cur;
        }

        public GauntletFightResult Current => _cur;
    }
}