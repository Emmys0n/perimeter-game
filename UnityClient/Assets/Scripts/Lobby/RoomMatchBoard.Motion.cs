using System;
using System.Collections.Generic;
using UnityEngine;

namespace Perimeter
{
    internal sealed partial class RoomMatchBoard
    {
        private RoomGame previousMotionState;
        private float diceStartedAt = -1;
        private readonly Dictionary<int, (int From, bool FromJail, int[] Path, float Start, float Duration)> pawnTravel = new();

        private void ResetMotion()
        {
            previousMotionState = null;
            diceStartedAt = -1;
            pawnTravel.Clear();
        }

        private void ObserveMotion(RoomGame game, int cellCount)
        {
            if (previousMotionState == game) return;
            var previous = previousMotionState;
            previousMotionState = game;
            if (previous == null) return;

            var now = Time.unscaledTime;
            var rolled = game.rollNumber > previous.rollNumber;
            if (rolled) diceStartedAt = now;
            var events = game.recentEvents ?? Array.Empty<RoomMatchEvent>();
            var lastDice = Array.FindLastIndex(events, item => item.kind == "dice");
            foreach (var player in game.players)
            {
                var before = Array.Find(previous.players, item => item.seat == player.seat);
                if (before == null || player.eliminated || (before.position == player.position && before.jailed == player.jailed))
                    continue;

                var rolledHere = rolled && game.lastRollSeat == player.seat;
                var path = new List<int>();
                var cursor = before.position;
                if (rolledHere && lastDice >= 0 && events[lastDice].position == cursor)
                {
                    for (var index = lastDice + 1; index < events.Length; index++)
                    {
                        var entry = events[index];
                        if (entry.seat != player.seat || entry.kind is not ("roll" or "chance_move")) continue;
                        var target = (cursor + entry.steps + cellCount) % cellCount;
                        if (entry.steps == 0 || target != entry.position) continue;
                        var direction = Math.Sign(entry.steps);
                        for (var count = 0; count < Math.Abs(entry.steps); count++)
                        {
                            cursor = (cursor + direction + cellCount) % cellCount;
                            path.Add(cursor);
                        }
                    }
                }
                else if (!rolledHere && previous.turnSeat == player.seat &&
                    previous.pendingEvent is { kind: "reverse", steps: < 0 } reverse &&
                    (cursor + reverse.steps + cellCount) % cellCount == player.position)
                {
                    for (var count = 0; count < -reverse.steps; count++)
                    {
                        cursor = (cursor - 1 + cellCount) % cellCount;
                        path.Add(cursor);
                    }
                }

                if (path.Count == 0 || path[^1] != player.position) path.Add(player.position);
                var start = rolledHere ? now + BoardDieMotion.Duration * .78f : now;
                var duration = Mathf.Clamp(path.Count * .064f, .29f, 1.5f);
                pawnTravel[player.seat] = (before.position, before.jailed, path.ToArray(), start, duration);
            }
        }

        private void AnimatePawn(RectTransform pawn, RectTransform board, RectTransform[] faces, int seat, float size)
        {
            if (!pawnTravel.TryGetValue(seat, out var travel)) return;
            if (Time.unscaledTime >= travel.Start + travel.Duration)
            {
                pawnTravel.Remove(seat);
                return;
            }

            var points = new Vector2[travel.Path.Length + 1];
            var origin = faces[travel.From];
            var start = origin.rect.center;
            if (travel.FromJail)
                start = new Vector2(origin.rect.xMin + size, origin.rect.yMin + size);
            points[0] = BoardPoint(origin, start);
            for (var i = 0; i < travel.Path.Length - 1; i++)
            {
                var face = faces[travel.Path[i]];
                points[i + 1] = BoardPoint(face, face.rect.center);
            }
            points[^1] = pawn.anchoredPosition;
            pawn.gameObject.AddComponent<BoardPawnMotion>().Initialize(pawn, points, travel.Start, travel.Duration);

            Vector2 BoardPoint(RectTransform face, Vector2 point) =>
                (Vector2)board.InverseTransformPoint(face.TransformPoint(point)) + new Vector2(-size / 2, size / 2);
        }
    }

    internal sealed class BoardPawnMotion : MonoBehaviour
    {
        private RectTransform pawn;
        private Vector2[] points;
        private float start;
        private float duration;

        public void Initialize(RectTransform rect, Vector2[] path, float begins, float length)
        {
            pawn = rect;
            points = path;
            start = begins;
            duration = length;
            Update();
        }

        private void Update()
        {
            if (pawn == null) return;
            var progress = Mathf.Clamp01((Time.unscaledTime - start) / duration);
            if (progress >= 1)
            {
                pawn.anchoredPosition = points[^1];
                enabled = false;
                return;
            }

            var distance = progress * (points.Length - 1);
            var leg = Mathf.FloorToInt(distance);
            var fraction = distance - leg;
            pawn.anchoredPosition = Vector2.Lerp(points[leg], points[leg + 1], fraction)
                + Vector2.up * (Mathf.Sin(Mathf.PI * fraction) * (points.Length == 2 ? 12 : 3));
        }
    }

    internal sealed class BoardDieMotion : MonoBehaviour
    {
        public const float Duration = .55f;
        private RectTransform die;
        private GameObject[] dots;
        private int[][] layouts;
        private Vector2 origin;
        private int finalFace;
        private float started;
        private int direction;
        private int shownFace;

        public void Initialize(RectTransform rect, GameObject[] pips, int[][] faces, int result, float rolledAt, int spin)
        {
            die = rect;
            dots = pips;
            layouts = faces;
            origin = rect.anchoredPosition;
            finalFace = result;
            started = rolledAt;
            direction = spin;
            Update();
        }

        private void Update()
        {
            if (die == null) return;
            var progress = Mathf.Clamp01((Time.unscaledTime - started) / Duration);
            if (progress >= 1)
            {
                Paint(finalFace);
                die.localRotation = Quaternion.identity;
                die.localScale = Vector3.one;
                die.anchoredPosition = origin;
                enabled = false;
                return;
            }

            Paint(1 + (Mathf.FloorToInt(progress * 9) + (direction > 0 ? 1 : 4)) % 6);
            var bounce = Mathf.Sin(progress * Mathf.PI);
            var swing = Mathf.Sin(progress * Mathf.PI * 4) * (1 - progress);
            die.localRotation = Quaternion.Euler(0, 0, direction * 110 * swing);
            die.localScale = Vector3.one * (1 + .23f * bounce);
            die.anchoredPosition = origin + Vector2.up * (bounce * 8);
        }

        private void Paint(int face)
        {
            if (face == shownFace) return;
            for (var index = 0; index < dots.Length; index++) dots[index].SetActive(Array.IndexOf(layouts[face], index) >= 0);
            shownFace = face;
        }
    }
}
