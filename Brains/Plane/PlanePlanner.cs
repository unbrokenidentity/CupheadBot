using System;
using UnityEngine;

namespace CupheadBot
{
    internal static class PlanePlanner
    {
        // Keep all root actions alive through the final beam step.
        private static readonly int[] StepBeamWidths = { 18, 36, 36, 36 };
        private const int MaxBeamWidth = 36;
        private const int MaxCandidates = 768; // 36 * 18 = 648
        private const int MaxTerminalChecks = 18;
        private const int NumSteps = PlaneManeuvers.NumSteps;

        private struct BeamNode
        {
            public PlaneSimState State;
            public int RootIdx;
            public int Action0;
            public int Action1;
            public int Action2;
            public int Action3;
            public int Action4;
            public ScoreRank IntermediateScore;
        }

        private static readonly BeamNode[] _beamCurr = new BeamNode[MaxBeamWidth];
        private static readonly BeamNode[] _beamNext = new BeamNode[MaxCandidates];
        private static readonly PlaneSimResult[] _finalResults = new PlaneSimResult[MaxCandidates];
        private static readonly ScoreRank[] _prelimScores = new ScoreRank[MaxCandidates];
        private static readonly ScoreRank[] _finalScores = new ScoreRank[MaxCandidates];
        private static readonly ScoreBreakdown[] _finalBreakdowns = new ScoreBreakdown[MaxCandidates];
        private static readonly int[] _terminalIndices = new int[MaxTerminalChecks];
        private static readonly bool[] _pickedForTerminal = new bool[MaxCandidates];
        private static readonly bool[] _usedRoot = new bool[24];
        private static readonly int[] _usedRootCount = new int[24];
        private static readonly bool[] _usedRootSameDir = new bool[24];
        private static readonly bool[] _pickedCand = new bool[MaxCandidates];
        private static readonly int[] _topCandIndices = new int[5];

        // Warm-start state persists across planner invocations
        private static readonly int[] _prevActions = new int[NumSteps];
        private static bool _prevPlanValid = false;
        private static int _prevStep0TicksElapsed = 0;

        public static void ResetState()
        {
            _prevPlanValid = false;
            _prevStep0TicksElapsed = 0;
            System.Array.Clear(_prevActions, 0, _prevActions.Length);
        }

        public static int Plan(
            WorldState state,
            float dt,
            int lastRootIdx,
            bool wasShrinkPressed,
            out PlaneSimResult bestResult,
            out float bestScore,
            Vector2[] predictedPathOut)
        {
            PlaneSimulator.PrepareFrame(state, dt);

            // Advance the warm-start window by the ticks actually spent executing the previous root step.
            if (_prevPlanValid)
            {
                if (lastRootIdx != _prevActions[0])
                {
                    _prevPlanValid = false;
                    _prevStep0TicksElapsed = 0;
                }
                else
                {
                    _prevStep0TicksElapsed++;
                    if (_prevStep0TicksElapsed >= PlaneManeuvers.StepLengths[0])
                    {
                        for (int i = 0; i < NumSteps - 1; i++)
                            _prevActions[i] = _prevActions[i + 1];
                        _prevStep0TicksElapsed = 0;
                    }
                }
            }

            PlaneScorer.ScoringContext scoreCtx = PlaneScorer.CreateContext(state);
            PlaneSimState rootState = PlaneSimulator.CreateInitialState(state, wasShrinkPressed);

            // Step 0: expand root maneuvers
            int candCount = 0;
            int step0Len = PlaneManeuvers.StepLengths[0];
            PlaneBrain.LastRootStatusCount = 0;
            for (int a = 0; a < PlaneManeuvers.All.Length; a++)
            {
                bool feasible = PlaneManeuvers.IsStepFeasible(a, in rootState, step0Len, dt, out string pruneReason);

                int statusSlot = PlaneBrain.LastRootStatusCount++;
                if (statusSlot < PlaneBrain.LastRootStatuses.Length)
                {
                    PlaneBrain.LastRootStatuses[statusSlot] = new RootBranchInfo
                    {
                        ActionName = PlaneManeuvers.All[a].Label,
                        Feasible = feasible,
                        PruneReason = feasible ? "" : (pruneReason ?? "Unknown")
                    };
                }

                if (!feasible)
                    continue;

                PlaneSimState next = rootState;
                PlaneSimulator.SimulateStep(state, ref next, a, 0, step0Len, dt, null);

                _beamNext[candCount++] = new BeamNode
                {
                    State = next,
                    RootIdx = a,
                    Action0 = a,
                    IntermediateScore = PlaneScorer.ScoreIntermediate(state, in next, in scoreCtx)
                };
            }

            // Keep all root maneuvers alive past Step 0 so none are pruned on a short lookahead
            int currCount = SelectDiverseBeam(candCount, StepBeamWidths[0], 0);

            // Steps 1..4: multi-step lookahead preserving root diversity
            for (int step = 1; step < NumSteps; step++)
            {
                candCount = 0;
                int tickStart = PlaneManeuvers.StepStarts[step];
                int stepLen = PlaneManeuvers.StepLengths[step];

                for (int b = 0; b < currCount; b++)
                {
                    BeamNode parent = _beamCurr[b];
                    for (int a = 0; a < PlaneManeuvers.All.Length; a++)
                    {
                        if (candCount >= MaxCandidates) break;
                        if (!PlaneManeuvers.IsStepFeasible(a, in parent.State, stepLen, dt))
                            continue;

                        PlaneSimState next = parent.State;
                        PlaneSimulator.SimulateStep(state, ref next, a, tickStart, stepLen, dt, null);

                        BeamNode child = parent;
                        child.State = next;
                        if (step == 1) child.Action1 = a;
                        else if (step == 2) child.Action2 = a;
                        else if (step == 3) child.Action3 = a;
                        else child.Action4 = a;
                        child.IntermediateScore = PlaneScorer.ScoreIntermediate(state, in next, in scoreCtx);
                        _beamNext[candCount++] = child;
                    }
                }

                if (step < NumSteps - 1)
                    currCount = SelectDiverseBeam(candCount, StepBeamWidths[step], step);
            }

            // Finalize beam horizon for every surviving candidate.
            for (int i = 0; i < candCount; i++)
            {
                _finalResults[i] = PlaneSimulator.FinalizeResult(in _beamNext[i].State);
                ScoreRank prelim = PlaneScorer.ScorePreliminary(
                    state,
                    _beamNext[i].RootIdx,
                    in _finalResults[i],
                    in scoreCtx,
                    out ScoreBreakdown prelimBreakdown);
                _prelimScores[i] = prelim;
                _finalScores[i] = prelim;
                _finalBreakdowns[i] = prelimBreakdown;
            }

            // Two-pass terminal evaluation: keep at least one candidate per unique root action,
            // then fill remaining slots by preliminary score.
            Array.Clear(_pickedForTerminal, 0, candCount);
            Array.Clear(_usedRoot, 0, _usedRoot.Length);
            int terminalCount = 0;
            while (terminalCount < MaxTerminalChecks && terminalCount < candCount)
            {
                int bestPreIdx = -1;
                ScoreRank bestPreScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedForTerminal[i]) continue;
                    int root = _beamNext[i].RootIdx;
                    if (_usedRoot[root]) continue;
                    if (_prelimScores[i] > bestPreScore)
                    {
                        bestPreScore = _prelimScores[i];
                        bestPreIdx = i;
                    }
                }
                if (bestPreIdx < 0) break;

                _pickedForTerminal[bestPreIdx] = true;
                _usedRoot[_beamNext[bestPreIdx].RootIdx] = true;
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
                    _finalResults[idx].BestEscapePolicy = PlaneSimulator.PolicyHold;
                    _finalResults[idx].TerminalChecked = true;
                }
                else
                {
                    PlaneSimulator.EvaluateTerminalPolicies(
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
                }

                ScoreRank s = PlaneScorer.Score(
                    state,
                    _beamNext[idx].RootIdx,
                    in _finalResults[idx],
                    in scoreCtx,
                    out ScoreBreakdown breakdown);

                float warmBonus = WarmStartBonus(in _finalResults[idx], _beamNext[idx]);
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

            // Update each surviving root action's final status from its best candidate.
            for (int slot = 0; slot < PlaneBrain.LastRootStatusCount && slot < PlaneManeuvers.All.Length; slot++)
            {
                RootBranchInfo status = PlaneBrain.LastRootStatuses[slot];
                if (!status.Feasible) continue;

                int bestRootIdx = -1;
                ScoreRank bestRootRank = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_beamNext[i].RootIdx != slot) continue;
                    if (_finalScores[i] > bestRootRank)
                    {
                        bestRootRank = _finalScores[i];
                        bestRootIdx = i;
                    }
                }
                if (bestRootIdx < 0) continue;

                PlaneSimResult bestRootRes = _finalResults[bestRootIdx];
                status.SurvivalRank = bestRootRank.Survival;
                status.ConstraintRank = bestRootRank.Constraints;
                status.Utility = bestRootRank.Utility;
                status.AnyHit = bestRootRes.AnyHit;
                status.HitTick = bestRootRes.FirstHitTick;
                status.KillHazardName = bestRootRes.FirstHitHazardName;
                PlaneBrain.LastRootStatuses[slot] = status;
            }

            BeamNode winner = _beamNext[bestIdx];
            bestResult = _finalResults[bestIdx];
            PlaneBrain.LastPlanSequence =
                PlaneManeuvers.All[winner.Action0].Label + ">" + PlaneManeuvers.All[winner.Action1].Label + ">" +
                PlaneManeuvers.All[winner.Action2].Label + ">" + PlaneManeuvers.All[winner.Action3].Label + ">" +
                PlaneManeuvers.All[winner.Action4].Label;

            // Remember this plan for next tick's warm-start (shifted by one tick).
            if (!_prevPlanValid || winner.RootIdx != _prevActions[0])
                _prevStep0TicksElapsed = 0;
            _prevActions[0] = winner.Action0;
            _prevActions[1] = winner.Action1;
            _prevActions[2] = winner.Action2;
            _prevActions[3] = winner.Action3;
            _prevActions[4] = winner.Action4;
            _prevPlanValid = true;

            ReplaySequence(state, in rootState, in winner, bestResult.BestEscapePolicy, dt, predictedPathOut, PlaneBrain.PredictedShrunk);
            RecordTopRootCandidates(bestIdx, terminalCount);

            PlaneBrain.AltPathCount = 0;
            if (DebugOverlay.Enabled)
            {
                int altTotal = Mathf.Min(PlaneBrain.LastCandidateCount - 1, PlaneBrain.MaxAltPaths);
                for (int k = 0; k < altTotal; k++)
                {
                    int altCandIdx = _topCandIndices[k + 1];
                    PlaneSimResult altResult = _finalResults[altCandIdx];
                    ReplaySequence(state, in rootState, in _beamNext[altCandIdx], altResult.BestEscapePolicy, dt, PlaneBrain.AltPaths[k]);
                    PlaneBrain.AltPathHits[k] = altResult.AnyHit ||
                                               (altResult.TerminalChecked && altResult.EscapeWays == 0);
                    PlaneBrain.AltPathCount++;
                }
            }

            return winner.RootIdx;
        }

        public static int GetCachedIdxForOffset(int tickOffset)
        {
            if (!_prevPlanValid) return 0;
            for (int s = 0; s < NumSteps; s++)
            {
                if (tickOffset < PlaneManeuvers.StepStarts[s] + PlaneManeuvers.StepLengths[s])
                    return _prevActions[s];
            }
            return _prevActions[NumSteps - 1];
        }

        private static float WarmStartBonus(in PlaneSimResult res, in BeamNode node)
        {
            if (!_prevPlanValid || res.AnyHit)
                return 0f;

            float bonus = 0f;
            if (node.RootIdx == _prevActions[0])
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

        private static int SelectDiverseBeam(int candCount, int limit, int step)
        {
            if (candCount <= 0) return 0;

            Array.Clear(_usedRootCount, 0, _usedRootCount.Length);
            Array.Clear(_pickedCand, 0, candCount);
            int count = 0;

            // Inject the warm-start continuation first so it is never pruned by beam width.
            if (_prevPlanValid && count < limit)
            {
                int warmIdx = -1;
                ScoreRank warmScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (!MatchesWarmPrefix(_beamNext[i], step)) continue;
                    if (_beamNext[i].IntermediateScore > warmScore)
                    {
                        warmScore = _beamNext[i].IntermediateScore;
                        warmIdx = i;
                    }
                }
                if (warmIdx >= 0)
                {
                    _beamCurr[count++] = _beamNext[warmIdx];
                    _pickedCand[warmIdx] = true;
                    _usedRootCount[_beamNext[warmIdx].RootIdx]++;
                }
            }

            // Pick best candidate for each unique root action first
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                ScoreRank bestScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = _beamNext[i].RootIdx;
                    if (_usedRootCount[r] > 0) continue;
                    if (_beamNext[i].IntermediateScore > bestScore)
                    {
                        bestScore = _beamNext[i].IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                _pickedCand[bestIdx] = true;
                _usedRootCount[_beamNext[bestIdx].RootIdx]++;
            }

            // Preserve at least one same-direction continuation per root before backfilling
            Array.Clear(_usedRootSameDir, 0, _usedRootSameDir.Length);
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                ScoreRank bestScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = _beamNext[i].RootIdx;
                    if (_usedRootSameDir[r] || _usedRootCount[r] >= 2) continue;

                    int act = GetStepAction(in _beamNext[i], step);
                    if (PlaneManeuvers.All[act].AxisX != PlaneManeuvers.All[r].AxisX ||
                        PlaneManeuvers.All[act].AxisY != PlaneManeuvers.All[r].AxisY)
                        continue;

                    if (_beamNext[i].IntermediateScore > bestScore)
                    {
                        bestScore = _beamNext[i].IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                _pickedCand[bestIdx] = true;
                int root = _beamNext[bestIdx].RootIdx;
                _usedRootCount[root]++;
                _usedRootSameDir[root] = true;
            }

            // Fill any remaining slots with second-best branches
            while (count < limit && count < candCount)
            {
                int bestIdx = -1;
                ScoreRank bestScore = ScoreRank.Worst;
                for (int i = 0; i < candCount; i++)
                {
                    if (_pickedCand[i]) continue;
                    int r = _beamNext[i].RootIdx;
                    if (_usedRootCount[r] >= 2) continue;
                    if (_beamNext[i].IntermediateScore > bestScore)
                    {
                        bestScore = _beamNext[i].IntermediateScore;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                _beamCurr[count++] = _beamNext[bestIdx];
                _pickedCand[bestIdx] = true;
                _usedRootCount[_beamNext[bestIdx].RootIdx]++;
            }

            return count;
        }

        private static bool MatchesWarmPrefix(BeamNode n, int step)
        {
            if (step >= 0 && n.RootIdx != _prevActions[0]) return false;
            if (step >= 1 && n.Action1 != _prevActions[1]) return false;
            if (step >= 2 && n.Action2 != _prevActions[2]) return false;
            if (step >= 3 && n.Action3 != _prevActions[3]) return false;
            if (step >= 4 && n.Action4 != _prevActions[4]) return false;
            return true;
        }

        private static int GetStepAction(in BeamNode n, int step)
        {
            if (step == 1) return n.Action1;
            if (step == 2) return n.Action2;
            if (step == 3) return n.Action3;
            return n.Action4;
        }

        private static void ReplaySequence(
            WorldState state,
            in PlaneSimState rootState,
            in BeamNode node,
            int terminalPolicy,
            float dt,
            Vector2[] pathOut,
            bool[] shrunkOut = null)
        {
            PlaneSimState replay = rootState;
            PlaneSimulator.SimulateStep(state, ref replay, node.Action0, PlaneManeuvers.StepStarts[0], PlaneManeuvers.StepLengths[0], dt, pathOut, shrunkOut);
            PlaneSimulator.SimulateStep(state, ref replay, node.Action1, PlaneManeuvers.StepStarts[1], PlaneManeuvers.StepLengths[1], dt, pathOut, shrunkOut);
            PlaneSimulator.SimulateStep(state, ref replay, node.Action2, PlaneManeuvers.StepStarts[2], PlaneManeuvers.StepLengths[2], dt, pathOut, shrunkOut);
            PlaneSimulator.SimulateStep(state, ref replay, node.Action3, PlaneManeuvers.StepStarts[3], PlaneManeuvers.StepLengths[3], dt, pathOut, shrunkOut);
            PlaneSimulator.SimulateStep(state, ref replay, node.Action4, PlaneManeuvers.StepStarts[4], PlaneManeuvers.StepLengths[4], dt, pathOut, shrunkOut);
            PlaneSimulator.SimulateTerminal(
                state, ref replay, terminalPolicy,
                PlaneManeuvers.BeamHorizon, PlaneManeuvers.TerminalRolloutTicks, dt, pathOut, shrunkOut);
        }

        private static void RecordTopRootCandidates(int bestIdx, int terminalCount)
        {
            Array.Clear(_usedRoot, 0, _usedRoot.Length);
            PlaneBrain.LastCandidateCount = 0;

            AddCandidate(bestIdx);
            _usedRoot[_beamNext[bestIdx].RootIdx] = true;

            while (PlaneBrain.LastCandidateCount < PlaneBrain.LastCandidates.Length)
            {
                int nextIdx = -1;
                ScoreRank nextScore = ScoreRank.Worst;
                for (int k = 0; k < terminalCount; k++)
                {
                    int i = _terminalIndices[k];
                    if (i == bestIdx) continue;
                    int r = _beamNext[i].RootIdx;
                    if (_usedRoot[r]) continue;
                    if (_finalScores[i] > nextScore)
                    {
                        nextScore = _finalScores[i];
                        nextIdx = i;
                    }
                }
                if (nextIdx < 0) break;
                AddCandidate(nextIdx);
                _usedRoot[_beamNext[nextIdx].RootIdx] = true;
            }
        }

        private static void AddCandidate(int idx)
        {
            int slot = PlaneBrain.LastCandidateCount;
            _topCandIndices[slot] = idx;
            BeamNode n = _beamNext[idx];
            PlaneSimResult r = _finalResults[idx];
            ScoreRank rank = _finalScores[idx];
            PlaneBrain.LastCandidates[slot] = new CandidateInfo
            {
                Name = PlaneManeuvers.All[n.RootIdx].Label,
                PlanSequence = PlaneManeuvers.All[n.Action0].Label + ">" + PlaneManeuvers.All[n.Action1].Label + ">" +
                               PlaneManeuvers.All[n.Action2].Label + ">" + PlaneManeuvers.All[n.Action3].Label + ">" +
                               PlaneManeuvers.All[n.Action4].Label,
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
                FallDanger = false,
                EndOnPlat = false,
                EscapeWays = r.EscapeWays,
                TerminalScore = r.BestTerminalScore,
                BestEscapePolicy = r.BestEscapePolicy,
                Breakdown = _finalBreakdowns[idx]
            };
            PlaneBrain.LastCandidateCount = slot + 1;
        }
    }
}
