using System;
using UnityEngine;

namespace CupheadBot
{
    internal static class GroundPlanner
    {
        // Keep at least all feasible root actions alive through the final beam step.
        private static readonly int[] StepBeamWidths = { 16, 22, 20, 20 };
        private const int MaxBeamWidth = 24;
        private const int MaxCandidates = 512;
        private const int MaxTerminalChecks = 18;
        private const int NumSteps = GroundManeuvers.NumSteps;

        private struct BeamNode
        {
            public SimState State;
            public GroundManeuver RootAction;
            public GroundManeuver Action0;
            public GroundManeuver Action1;
            public GroundManeuver Action2;
            public GroundManeuver Action3;
            public GroundManeuver Action4;
            public bool UsedDash;
            public bool BrakeOnLand3;
            public bool BrakeOnLand4;
            public ScoreRank IntermediateScore;
        }

        private static readonly GroundManeuver[] _actions = (GroundManeuver[])Enum.GetValues(typeof(GroundManeuver));
        private static readonly BeamNode[] _beamCurr = new BeamNode[MaxBeamWidth];
        private static readonly BeamNode[] _beamNext = new BeamNode[MaxCandidates];
        private static readonly SimResult[] _finalResults = new SimResult[MaxCandidates];
        private static readonly ScoreRank[] _prelimScores = new ScoreRank[MaxCandidates];
        private static readonly ScoreRank[] _finalScores = new ScoreRank[MaxCandidates];
        private static readonly ScoreBreakdown[] _finalBreakdowns = new ScoreBreakdown[MaxCandidates];
        private static readonly bool[] _terminalChecked = new bool[MaxCandidates];
        private static readonly int[] _terminalIndices = new int[MaxTerminalChecks];
        private static readonly bool[] _pickedForTerminal = new bool[MaxCandidates];
        private static readonly bool[] _pickedCand = new bool[MaxCandidates];
        private static readonly bool[] _usedRoot = new bool[16];
        private static readonly bool[] _usedRootConstraint = new bool[16 * 3];
        private static readonly int[] _usedRootCount = new int[16];
        private static readonly int[] _usedRootDir = new int[16 * 3];
        private static readonly int[] _topCandIndices = new int[5];

        // Warm-start state persists across planner invocations
        private static readonly GroundManeuver[] _prevActions = new GroundManeuver[NumSteps];
        private static bool _prevPlanValid = false;
        private static int _prevStep0TicksElapsed = 0;

        public static void ResetState()
        {
            _prevPlanValid = false;
            _prevStep0TicksElapsed = 0;
            System.Array.Clear(_prevActions, 0, _prevActions.Length);
        }

        public static GroundManeuver Plan(
            WorldState state,
            float dt,
            float arenaCenterX,
            float bestSafePlatX,
            float lowestPlatY,
            int startPlatIdx,
            bool onDyingPlat,
            bool onFallThrough,
            GroundManeuver lastManeuver,
            out SimResult bestResult,
            out float bestScore,
            out bool anyGroundSafe,
            Vector2[] predictedPathOut)
        {
            GroundSimulator.PrepareFrame(state, dt);

            // Advance the warm-start window by the ticks actually spent executing the previous root step.
            if (_prevPlanValid)
            {
                if (lastManeuver != _prevActions[0])
                {
                    _prevPlanValid = false;
                    _prevStep0TicksElapsed = 0;
                }
                else
                {
                    _prevStep0TicksElapsed++;
                    if (_prevStep0TicksElapsed >= GroundManeuvers.StepLengths[0])
                    {
                        for (int i = 0; i < NumSteps - 1; i++)
                            _prevActions[i] = _prevActions[i + 1];
                        _prevStep0TicksElapsed = 0;
                    }
                }
            }

            if (_prevPlanValid && !state.Grounded &&
                state.JumpState == LevelPlayerMotor.JumpManager.State.Hold)
            {
                if (_prevActions[0] == GroundManeuver.JumpShort)
                    _prevActions[0] = GroundManeuver.JumpFull;
                else if (_prevActions[0] == GroundManeuver.JumpShortLeft)
                    _prevActions[0] = GroundManeuver.JumpFullLeft;
                else if (_prevActions[0] == GroundManeuver.JumpShortRight)
                    _prevActions[0] = GroundManeuver.JumpFullRight;
            }

            GroundScorer.ScoringContext scoreCtx = GroundScorer.CreateContext(state, dt, arenaCenterX, lowestPlatY, startPlatIdx);
            SimState rootState = GroundSimulator.CreateInitialState(state, startPlatIdx);

            // Step 0: expand all feasible root actions
            int candCount = 0;
            int step0Len = GroundManeuvers.StepLengths[0];
            GroundBrain.LastRootStatusCount = 0;
            for (int a = 0; a < _actions.Length; a++)
            {
                GroundManeuver man = _actions[a];
                string pruneReason = null;
                bool feasible = GroundManeuvers.IsBranchAllowed(man, in rootState, step0Len, dt);
                if (!feasible)
                {
                    pruneReason = (rootState.Dashing || rootState.DashStarting) ? "Dashing" : "JumpHold";
                }
                else
                {
                    feasible = GroundManeuvers.IsStepFeasible(
                        man, state, rootState, true, onFallThrough, lowestPlatY, out pruneReason);
                }

                int statusSlot = GroundBrain.LastRootStatusCount++;
                if (statusSlot < GroundBrain.LastRootStatuses.Length)
                {
                    GroundBrain.LastRootStatuses[statusSlot] = new RootBranchInfo
                    {
                        ActionName = man.ToString(),
                        Feasible = feasible,
                        PruneReason = feasible ? "" : (pruneReason ?? "Unknown")
                    };
                }

                if (!feasible)
                    continue;

                SimState next = rootState;
                GroundSimulator.SimulateStep(state, ref next, man, 0, step0Len, dt, null);

                _beamNext[candCount++] = new BeamNode
                {
                    State = next,
                    RootAction = man,
                    Action0 = man,
                    UsedDash = GroundManeuvers.IsDash(man),
                    IntermediateScore = GroundScorer.ScoreIntermediate(state, next, scoreCtx, bestSafePlatX)
                };
            }

            // Keep all root maneuvers alive past Step 0 so none are dropped on a 2-tick lookahead.
            int currCount = SelectDiverseBeam(candCount, StepBeamWidths[0], 0, ensureGroundNode: true);

            // Steps 1..4: expand beam with root-action diversity preserved
            for (int step = 1; step < NumSteps; step++)
            {
                candCount = 0;
                int tickStart = GroundManeuvers.StepStarts[step];
                int stepLen = GroundManeuvers.StepLengths[step];

                for (int b = 0; b < currCount; b++)
                {
                    BeamNode parent = _beamCurr[b];
                    bool stepOnFallPlat = parent.State.Grounded && parent.State.PlatIdx >= 0 &&
                                          parent.State.PlatIdx < state.Platforms.Count &&
                                          state.Platforms[parent.State.PlatIdx].CanFallThrough;

                    for (int a = 0; a < _actions.Length; a++)
                    {
                        if (candCount >= MaxCandidates) break;
                        GroundManeuver man = _actions[a];

                        if (!GroundManeuvers.IsBranchAllowed(man, in parent.State, stepLen, dt))
                            continue;
                        if (!GroundManeuvers.IsStepFeasible(man, state, parent.State, false, stepOnFallPlat, lowestPlatY))
                            continue;

                        SimState next = parent.State;
                        GroundSimulator.SimulateStep(state, ref next, man, tickStart, stepLen, dt, null);

                        BeamNode child = parent;
                        child.State = next;
                        if (step == 1) child.Action1 = man;
                        else if (step == 2) child.Action2 = man;
                        else if (step == 3) child.Action3 = man;
                        else child.Action4 = man;
                        if (GroundManeuvers.IsDash(man)) child.UsedDash = true;
                        child.IntermediateScore = GroundScorer.ScoreIntermediate(state, next, scoreCtx, bestSafePlatX);
                        _beamNext[candCount++] = child;

                        if (step >= 3 && state.FloorIsDangerous && !parent.State.Grounded &&
                            (man == GroundManeuver.WalkLeft || man == GroundManeuver.WalkRight ||
                             man == GroundManeuver.JumpFullLeft || man == GroundManeuver.JumpFullRight) &&
                            candCount < MaxCandidates)
                        {
                            SimState nextBrake = parent.State;
                            GroundSimulator.SimulateStep(state, ref nextBrake, man, tickStart, stepLen, dt, null, null, null, null, true);
                            if (nextBrake.Grounded && nextBrake.PlatIdx >= 0)
                            {
                                BeamNode childBrake = parent;
                                childBrake.State = nextBrake;
                                if (step == 3) { childBrake.Action3 = man; childBrake.BrakeOnLand3 = true; }
                                else { childBrake.Action4 = man; childBrake.BrakeOnLand4 = true; }
                                childBrake.IntermediateScore = GroundScorer.ScoreIntermediate(state, nextBrake, scoreCtx, bestSafePlatX);
                                _beamNext[candCount++] = childBrake;
                            }
                        }
                    }
                }

                if (step < NumSteps - 1)
                    currCount = SelectDiverseBeam(candCount, StepBeamWidths[step], step, ensureGroundNode: true);
            }

            // Finalize beam horizon for every surviving candidate.
            anyGroundSafe = false;
            for (int i = 0; i < candCount; i++)
            {
                _finalResults[i] = GroundSimulator.FinalizeResult(state, in _beamNext[i].State, GroundManeuvers.BeamHorizon, dt);
                _terminalChecked[i] = false;

                bool endsOnDying = _finalResults[i].EndOnPlatform && GroundScorer.IsPlatformDyingCached(_finalResults[i].EndPlatIdx);
                bool endsSafeOnFloor = !state.FloorIsDangerous || _finalResults[i].EndOnPlatform;
                if (!onDyingPlat && !endsOnDying && endsSafeOnFloor &&
                    !_finalResults[i].AnyHit && !_finalResults[i].EndFallingOverDanger &&
                    GroundManeuvers.IsGround(_beamNext[i].RootAction))
                {
                    anyGroundSafe = true;
                }

                ScoreRank prelim = GroundScorer.ScorePreliminary(
                    state,
                    _beamNext[i].RootAction,
                    _beamNext[i].UsedDash,
                    in _finalResults[i],
                    in scoreCtx,
                    bestSafePlatX,
                    lowestPlatY,
                    startPlatIdx,
                    out ScoreBreakdown prelimBreakdown);
                _prelimScores[i] = prelim;
                _finalScores[i] = prelim;
                _finalBreakdowns[i] = prelimBreakdown;
            }

            // Three-pass terminal evaluation: keep at least one candidate per unique root action,
            // then one per unique (root, constraints) pair, then fill remaining slots by preliminary score.
            Array.Clear(_pickedForTerminal, 0, candCount);
            Array.Clear(_usedRoot, 0, _usedRoot.Length);
            Array.Clear(_usedRootConstraint, 0, _usedRootConstraint.Length);
            int terminalCount = 0;
            while (terminalCount < MaxTerminalChecks && terminalCount < candCount)
            {
                int bestPreIdx = -1;
                ScoreRank bestPreScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedForTerminal[i]) continue;
                    int root = (int)_beamNext[i].RootAction;
                    if (_usedRoot[root]) continue;
                    if (_prelimScores[i] > bestPreScore)
                    {
                        bestPreScore = _prelimScores[i];
                        bestPreIdx = i;
                    }
                }
                if (bestPreIdx < 0) break;

                _pickedForTerminal[bestPreIdx] = true;
                int bestRoot = (int)_beamNext[bestPreIdx].RootAction;
                int bestConstraint = ClampConstraint(_prelimScores[bestPreIdx].Constraints);
                _usedRoot[bestRoot] = true;
                _usedRootConstraint[bestRoot * 3 + bestConstraint] = true;
                _terminalIndices[terminalCount++] = bestPreIdx;
            }
            while (terminalCount < MaxTerminalChecks && terminalCount < candCount)
            {
                int bestPreIdx = -1;
                ScoreRank bestPreScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedForTerminal[i]) continue;
                    int root = (int)_beamNext[i].RootAction;
                    int constraint = ClampConstraint(_prelimScores[i].Constraints);
                    if (_usedRootConstraint[root * 3 + constraint]) continue;
                    if (_prelimScores[i] > bestPreScore)
                    {
                        bestPreScore = _prelimScores[i];
                        bestPreIdx = i;
                    }
                }
                if (bestPreIdx < 0) break;

                _pickedForTerminal[bestPreIdx] = true;
                int bestRoot = (int)_beamNext[bestPreIdx].RootAction;
                int bestConstraint = ClampConstraint(_prelimScores[bestPreIdx].Constraints);
                _usedRootConstraint[bestRoot * 3 + bestConstraint] = true;
                _terminalIndices[terminalCount++] = bestPreIdx;
            }
            while (terminalCount < MaxTerminalChecks && terminalCount < candCount)
            {
                int bestPreIdx = -1;
                ScoreRank bestPreScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedForTerminal[i]) continue;
                    if (_prelimScores[i] > bestPreScore)
                    {
                        bestPreScore = _prelimScores[i];
                        bestPreIdx = i;
                    }
                }
                if (bestPreIdx < 0) break;

                _pickedForTerminal[bestPreIdx] = true;
                _terminalIndices[terminalCount++] = bestPreIdx;
            }

            int bestIdx = terminalCount > 0 ? _terminalIndices[0] : 0;
            ScoreRank bestRank = ScoreRank.Worst;

            for (int k = 0; k < terminalCount; k++)
            {
                int idx = _terminalIndices[k];
                if (_finalResults[idx].AnyHardHit)
                {
                    _finalResults[idx].EscapeWays = 0;
                    _finalResults[idx].BestTerminalScore = -50000f;
                    _finalResults[idx].BestEscapePolicy = GroundSimulator.PolicyHold;
                    _finalResults[idx].TerminalChecked = true;
                    _terminalChecked[idx] = true;
                }
                else
                {
                    GroundSimulator.EvaluateTerminalPolicies(
                        state,
                        in _beamNext[idx].State,
                        dt,
                        out int escapeWays,
                        out float bestTerminalScore,
                        out int bestPolicy);

                    _finalResults[idx].EscapeWays = escapeWays;
                    _finalResults[idx].BestTerminalScore = bestTerminalScore;
                    _finalResults[idx].BestEscapePolicy = bestPolicy;
                    _finalResults[idx].TerminalChecked = true;
                    _terminalChecked[idx] = true;
                }

                ScoreRank s = GroundScorer.Score(
                    state,
                    _beamNext[idx].RootAction,
                    _beamNext[idx].UsedDash,
                    in _finalResults[idx],
                    in scoreCtx,
                    bestSafePlatX,
                    lowestPlatY,
                    startPlatIdx,
                    out ScoreBreakdown breakdown);

                float warmBonus = WarmStartBonus(idx, in _finalResults[idx], _beamNext[idx]);
                s = s.WithUtility(warmBonus);
                breakdown.WarmStartBonus = warmBonus;
                _finalBreakdowns[idx] = breakdown;
                _finalScores[idx] = s;

                if (s > bestRank)
                {
                    bestRank = s;
                    bestIdx = idx;
                }
            }

            if (terminalCount == 0 && candCount > 0)
            {
                bestRank = _finalScores[0];
                bestIdx = 0;
            }
            bestScore = bestRank.ToDisplayScore();

            // Update each surviving root action's final status from its best terminal-checked
            // candidate. Unchecked candidates only have preliminary scores and must not be shown
            // as final winners (they can look like clean (5,1) branches by accident).
            for (int slot = 0; slot < GroundBrain.LastRootStatusCount && slot < _actions.Length; slot++)
            {
                RootBranchInfo status = GroundBrain.LastRootStatuses[slot];
                if (!status.Feasible) continue;

                int bestRootIdx = -1;
                ScoreRank bestRootRank = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (!_terminalChecked[i]) continue;
                    if ((int)_beamNext[i].RootAction != slot) continue;
                    if (_finalScores[i] > bestRootRank)
                    {
                        bestRootRank = _finalScores[i];
                        bestRootIdx = i;
                    }
                }
                if (bestRootIdx < 0) continue;

                SimResult bestRootRes = _finalResults[bestRootIdx];
                status.SurvivalRank = bestRootRank.Survival;
                status.ConstraintRank = bestRootRank.Constraints;
                status.Utility = bestRootRank.Utility;
                status.AnyHit = bestRootRes.AnyHit;
                status.HitTick = bestRootRes.FirstHitTick;
                status.KillHazardName = bestRootRes.FirstHitHazardName;
                GroundBrain.LastRootStatuses[slot] = status;
            }

            BeamNode winner = _beamNext[bestIdx];
            bestResult = _finalResults[bestIdx];
            GroundBrain.LastPlanSequence =
                winner.Action0.ToString() + ">" + winner.Action1.ToString() + ">" +
                winner.Action2.ToString() + ">" + winner.Action3.ToString() + ">" +
                winner.Action4.ToString();

            // Remember this plan for next tick's warm-start (shifted by one tick).
            if (!_prevPlanValid || winner.RootAction != _prevActions[0])
                _prevStep0TicksElapsed = 0;
            _prevActions[0] = winner.Action0;
            _prevActions[1] = winner.Action1;
            _prevActions[2] = winner.Action2;
            _prevActions[3] = winner.Action3;
            _prevActions[4] = winner.Action4;
            _prevPlanValid = true;

            ReplaySequence(
                state, in rootState, in winner, bestResult.BestEscapePolicy, dt, predictedPathOut,
                GroundBrain.PredictedGrounded, GroundBrain.PredictedDashing, GroundBrain.PredictedVelYNorm);
            RecordTopRootCandidates(bestIdx, terminalCount);

            // Replay top alternative branches when the overlay is visible
            GroundBrain.AltPathCount = 0;
            if (DebugOverlay.Enabled)
            {
                int altTotal = Mathf.Min(GroundBrain.LastCandidateCount - 1, GroundBrain.MaxAltPaths);
                for (int k = 0; k < altTotal; k++)
                {
                    int altCandIdx = _topCandIndices[k + 1];
                    SimResult altResult = _finalResults[altCandIdx];
                    ReplaySequence(state, in rootState, in _beamNext[altCandIdx], altResult.BestEscapePolicy, dt, GroundBrain.AltPaths[k]);
                    GroundBrain.AltPathHits[k] = altResult.AnyHit || altResult.EndFallingOverDanger ||
                                                 (altResult.TerminalChecked && altResult.EscapeWays == 0);
                    GroundBrain.AltPathCount++;
                }
            }

            return winner.RootAction;
        }

        public static GroundManeuver GetCachedActionForOffset(int tickOffset)
        {
            if (!_prevPlanValid) return GroundManeuver.Stand;
            for (int s = 0; s < NumSteps; s++)
            {
                if (tickOffset < GroundManeuvers.StepStarts[s] + GroundManeuvers.StepLengths[s])
                    return _prevActions[s];
            }
            return _prevActions[NumSteps - 1];
        }

        private static float WarmStartBonus(int idx, in SimResult res, in BeamNode node)
        {
            if (!_prevPlanValid || res.AnyHit)
                return 0f;

            float bonus = 0f;
            if (node.RootAction == _prevActions[0])
                bonus += 140f;
            if (node.Action1 == _prevActions[1])
                bonus += 50f;
            if (node.Action2 == _prevActions[2])
                bonus += 50f;
            if (node.Action3 == _prevActions[3])
                bonus += 50f;
            if (node.Action4 == _prevActions[4])
                bonus += 50f;
            return bonus;
        }

        private static int SelectDiverseBeam(int candCount, int limit, int step, bool ensureGroundNode)
        {
            if (candCount <= 0) return 0;

            Array.Clear(_usedRootCount, 0, _usedRootCount.Length);
            Array.Clear(_usedRootDir, 0, _usedRootDir.Length);
            Array.Clear(_pickedCand, 0, candCount);
            int count = 0;

            // Inject the warm-start continuation first so it is never pruned by beam width.
            if (_prevPlanValid && count < limit)
            {
                int warmIdx = -1;
                ScoreRank warmScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (!MatchesWarmPrefix(i, step)) continue;
                    if (_beamNext[i].IntermediateScore > warmScore)
                    {
                        warmScore = _beamNext[i].IntermediateScore;
                        warmIdx = i;
                    }
                }
                if (warmIdx >= 0)
                {
                    _beamCurr[count++] = _beamNext[warmIdx];
                    MarkPickedCand(warmIdx, step);
                }
            }

            // Unique root actions first.
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                ScoreRank bestScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = (int)_beamNext[i].RootAction;
                    if (_usedRootCount[r] > 0) continue;
                    if (_beamNext[i].IntermediateScore > bestScore)
                    {
                        bestScore = _beamNext[i].IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                MarkPickedCand(bestIdx, step);
            }

            if (ensureGroundNode && count > 0)
            {
                bool hasGround = false;
                for (int i = 0; i < count; i++)
                {
                    if (GroundManeuvers.IsGround(_beamCurr[i].RootAction)) { hasGround = true; break; }
                }
                if (!hasGround)
                {
                    int bestGround = -1;
                    ScoreRank bestGroundScore = ScoreRank.Worst;
                    for (int j = 0; j < candCount; j++)
                    {
                        if (GroundManeuvers.IsGround(_beamNext[j].RootAction) && _beamNext[j].IntermediateScore > bestGroundScore)
                        {
                            bestGroundScore = _beamNext[j].IntermediateScore;
                            bestGround = j;
                        }
                    }
                    if (bestGround >= 0)
                    {
                        if (!_pickedCand[bestGround])
                        {
                            int replaceIdx = count - 1;
                            UnmarkPickedBeamNode(_beamCurr[replaceIdx], step);
                            _beamCurr[replaceIdx] = _beamNext[bestGround];
                            MarkPickedCand(bestGround, step);
                        }
                    }
                }
            }

            // Guarantee at least one dash-free branch continuing each root's own direction survives.
            if (count < limit)
            {
                for (int r = 0; r < _usedRootCount.Length && count < limit; r++)
                {
                    if (_usedRootCount[r] <= 0) continue;

                    bool hasNoDashMainDir = false;
                    for (int k = 0; k < count; k++)
                    {
                        BeamNode picked = _beamCurr[k];
                        if ((int)picked.RootAction != r) continue;
                        if (picked.UsedDash) continue;
                        if (step > 0 && GetBeamDirection(GetBeamStepAction(in picked, step)) != GetBeamDirection(picked.RootAction))
                            continue;
                        hasNoDashMainDir = true;
                        break;
                    }
                    if (hasNoDashMainDir) continue;

                    int bestIdx = -1;
                    ScoreRank bestScore = ScoreRank.Worst;
                    for (int i = 0; i < candCount; i++)
                    {
                        if (_pickedCand[i]) continue;
                        BeamNode n = _beamNext[i];
                        if ((int)n.RootAction != r) continue;
                        if (n.UsedDash) continue;
                        if (step > 0 && GetBeamDirection(GetBeamStepAction(in n, step)) != GetBeamDirection(n.RootAction))
                            continue;
                        if (n.IntermediateScore > bestScore)
                        {
                            bestScore = n.IntermediateScore;
                            bestIdx = i;
                        }
                    }
                    if (bestIdx >= 0)
                    {
                        _beamCurr[count++] = _beamNext[bestIdx];
                        MarkPickedCand(bestIdx, step);
                    }
                }
            }

            // Fill with branches that continue a root's own direction (e.g. JumpFullRight staying
            // rightward after Step 1) so a mid-air reversal cannot crowd them out.
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                ScoreRank bestScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    BeamNode n = _beamNext[i];
                    int r = (int)n.RootAction;
                    if (_usedRootCount[r] >= 4) continue;
                    int dir = GetBeamDirection(GetBeamStepAction(in n, step));
                    if (_usedRootDir[r * 3 + dir] > 0) continue;
                    if (dir != GetBeamDirection(n.RootAction)) continue;
                    if (n.IntermediateScore > bestScore)
                    {
                        bestScore = n.IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                MarkPickedCand(bestIdx, step);
            }

            // Fill with unused directions (left/right/center) per root action.
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                ScoreRank bestScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    BeamNode n = _beamNext[i];
                    int r = (int)n.RootAction;
                    if (_usedRootCount[r] >= 4) continue;
                    int dir = GetBeamDirection(GetBeamStepAction(in n, step));
                    if (_usedRootDir[r * 3 + dir] > 0) continue;
                    if (n.IntermediateScore > bestScore)
                    {
                        bestScore = n.IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                MarkPickedCand(bestIdx, step);
            }

            // Fill remaining slots with second-best branches per root action.
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                ScoreRank bestScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = (int)_beamNext[i].RootAction;
                    if (_usedRootCount[r] >= 4) continue;
                    if (_beamNext[i].IntermediateScore > bestScore)
                    {
                        bestScore = _beamNext[i].IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                MarkPickedCand(bestIdx, step);
            }

            // Final fill without the per-root < 4 cap when few roots are available (e.g. airborne).
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                ScoreRank bestScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    if (_beamNext[i].IntermediateScore > bestScore)
                    {
                        bestScore = _beamNext[i].IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                MarkPickedCand(bestIdx, step);
            }

            return count;
        }

        private static int ClampConstraint(int constraints)
        {
            return Mathf.Clamp(constraints, 0, 2);
        }

        private static GroundManeuver GetBeamStepAction(in BeamNode n, int step)
        {
            switch (step)
            {
                case 0: return n.Action0;
                case 1: return n.Action1;
                case 2: return n.Action2;
                case 3: return n.Action3;
                default: return n.Action4;
            }
        }

        private static int GetBeamDirection(GroundManeuver m)
        {
            switch (m)
            {
                case GroundManeuver.WalkLeft:
                case GroundManeuver.JumpShortLeft:
                case GroundManeuver.JumpFullLeft:
                case GroundManeuver.DashLeft:
                case GroundManeuver.DuckDashLeft:
                    return 1;
                case GroundManeuver.WalkRight:
                case GroundManeuver.JumpShortRight:
                case GroundManeuver.JumpFullRight:
                case GroundManeuver.DashRight:
                case GroundManeuver.DuckDashRight:
                    return 2;
                default:
                    return 0;
            }
        }

        private static void MarkPickedCand(int idx, int step)
        {
            _pickedCand[idx] = true;
            BeamNode n = _beamNext[idx];
            int root = (int)n.RootAction;
            int dir = GetBeamDirection(GetBeamStepAction(in n, step));
            _usedRootCount[root]++;
            _usedRootDir[root * 3 + dir]++;
        }

        private static void UnmarkPickedBeamNode(in BeamNode n, int step)
        {
            int root = (int)n.RootAction;
            int dir = GetBeamDirection(GetBeamStepAction(in n, step));
            if (_usedRootCount[root] > 0) _usedRootCount[root]--;
            if (_usedRootDir[root * 3 + dir] > 0) _usedRootDir[root * 3 + dir]--;
        }

        private static bool MatchesWarmPrefix(int idx, int step)
        {
            BeamNode n = _beamNext[idx];
            if (step >= 0 && n.RootAction != _prevActions[0]) return false;
            if (step >= 1 && n.Action1 != _prevActions[1]) return false;
            if (step >= 2 && n.Action2 != _prevActions[2]) return false;
            if (step >= 3 && n.Action3 != _prevActions[3]) return false;
            if (step >= 4 && n.Action4 != _prevActions[4]) return false;
            return true;
        }

        private static void ReplaySequence(
            WorldState state,
            in SimState rootState,
            in BeamNode node,
            int terminalPolicy,
            float dt,
            Vector2[] pathOut,
            bool[] groundedOut = null,
            bool[] dashOut = null,
            float[] velYOut = null)
        {
            SimState replay = rootState;
            GroundSimulator.SimulateStep(state, ref replay, node.Action0, GroundManeuvers.StepStarts[0], GroundManeuvers.StepLengths[0], dt, pathOut, groundedOut, dashOut, velYOut);
            GroundSimulator.SimulateStep(state, ref replay, node.Action1, GroundManeuvers.StepStarts[1], GroundManeuvers.StepLengths[1], dt, pathOut, groundedOut, dashOut, velYOut);
            GroundSimulator.SimulateStep(state, ref replay, node.Action2, GroundManeuvers.StepStarts[2], GroundManeuvers.StepLengths[2], dt, pathOut, groundedOut, dashOut, velYOut);
            GroundSimulator.SimulateStep(state, ref replay, node.Action3, GroundManeuvers.StepStarts[3], GroundManeuvers.StepLengths[3], dt, pathOut, groundedOut, dashOut, velYOut, node.BrakeOnLand3);
            GroundSimulator.SimulateStep(state, ref replay, node.Action4, GroundManeuvers.StepStarts[4], GroundManeuvers.StepLengths[4], dt, pathOut, groundedOut, dashOut, velYOut, node.BrakeOnLand4);
            GroundSimulator.SimulateTerminal(
                state, ref replay, terminalPolicy,
                GroundManeuvers.BeamHorizon, GroundManeuvers.TerminalRolloutTicks, dt, pathOut,
                groundedOut, dashOut, velYOut);
        }

        private static void RecordTopRootCandidates(int bestIdx, int terminalCount)
        {
            Array.Clear(_usedRoot, 0, _usedRoot.Length);
            GroundBrain.LastCandidateCount = 0;

            AddCandidate(bestIdx);
            _usedRoot[(int)_beamNext[bestIdx].RootAction] = true;

            while (GroundBrain.LastCandidateCount < GroundBrain.LastCandidates.Length)
            {
                int nextIdx = -1;
                ScoreRank nextScore = ScoreRank.Worst;
                for (int k = 0; k < terminalCount; k++)
                {
                    int i = _terminalIndices[k];
                    if (i == bestIdx) continue;
                    int r = (int)_beamNext[i].RootAction;
                    if (_usedRoot[r]) continue;
                    if (_finalScores[i] > nextScore)
                    {
                        nextScore = _finalScores[i];
                        nextIdx = i;
                    }
                }
                if (nextIdx < 0) break;
                AddCandidate(nextIdx);
                _usedRoot[(int)_beamNext[nextIdx].RootAction] = true;
            }
        }

        private static void AddCandidate(int idx)
        {
            int slot = GroundBrain.LastCandidateCount;
            _topCandIndices[slot] = idx;
            BeamNode n = _beamNext[idx];
            SimResult r = _finalResults[idx];
            ScoreRank rank = _finalScores[idx];
            GroundBrain.LastCandidates[slot] = new CandidateInfo
            {
                Name = n.RootAction.ToString(),
                PlanSequence = n.Action0.ToString() + ">" + n.Action1.ToString() + ">" +
                               n.Action2.ToString() + ">" + n.Action3.ToString() + ">" +
                               n.Action4.ToString(),
                Score = rank.ToDisplayScore(),
                SurvivalRank = rank.Survival,
                ConstraintRank = rank.Constraints,
                Utility = rank.Utility,
                AnyHit = r.AnyHit,
                HitTick = r.FirstHitTick,
                KillHazardName = r.FirstHitHazardName,
                KillHazardId = r.FirstHitHazardId,
                SimHitPos = r.FirstHitSimPos,
                SimKillHazPos = r.FirstHitHazPos,
                MinDist = r.MinHazardDist,
                FallDanger = r.EndFallingOverDanger,
                EndOnPlat = r.EndOnPlatform,
                EscapeWays = r.EscapeWays,
                TerminalScore = r.BestTerminalScore,
                BestEscapePolicy = r.BestEscapePolicy,
                Breakdown = _finalBreakdowns[idx]
            };
            GroundBrain.LastCandidateCount = slot + 1;
        }
    }
}
