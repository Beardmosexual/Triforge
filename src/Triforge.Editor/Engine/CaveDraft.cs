using Triforge.Api;

namespace Triforge.Editor.Engine;

/// <summary>Carve the room's own ceiling and sloping rock walls around the planner's connected doorways.</summary>
internal static class CaveDraft
{
    internal static Dictionary<int,DungeonDraft.Chamber> Carve(DungeonDraft plan, DungeonDraft.Settings settings,
        byte floor, byte[] header, List<DungeonDraft.Patrol> patrols, Func<int,int> slot, HashSet<int> stairs)
    {
        // Do not inherit a water plane, torch darkness or special collision from a donor room.
        header[0] = 0;
        var rooms = plan.Furnish(settings with { Decor = 0 }, floor, header, patrols, slot, stairs);
        foreach (var cell in rooms.Keys.ToArray())
        {
            var room = rooms[cell];
            bool landing = stairs.Contains(cell);
            var random = new Random(unchecked(settings.Seed * 7381 + cell * 92171 + plan.Variation * 13007));
            int style = plan.Styles.GetValueOrDefault(cell, settings.Style);
            if (style == 0) style = random.Next(1, 4);
            // Keep the midpoint of each outer wall accessible. The floor planner can
            // extend this cave later without removing a saved wall or clearing an obstacle.
            var rock = new List<RoomObject>();
            const int left = 2, right = 61, top = 4, bottom = 61;
            void Piece(int id, int x, int y, int size = 0) =>
                rock.Add(RoomObjectBytes.Make(1, id, x, y, size >> 2, size & 3));
            // A diagonal wall is five tiles high, with a run of 6 + size.
            // The matching solid triangle ends one column short of its exposed lip.
            int Span() => style == 3 ? random.Next(6, 11) : random.Next(7, 20);
            int nw = Span(), sw = Span(), ne = Span(), se = Span();
            if (landing) ne = 8;
            if (style == 2)
            {
                // Project four rock shoulders into the room. They constrain each passage
                // independently, then flare into a shared space around the center.
                for (int quadrant = 0; quadrant < 4; quadrant++)
                {
                    bool eastSide = quadrant >= 2, lower = quadrant % 2 == 1;
                    bool cache = quadrant == 0 && room.Prize != null;
                    int dx = cache ? 16 : random.Next(0, 2) == 0 && room.Guards.Count == 0 ? 24 : 20;
                    int dy = cache ? 16 : random.Next(0, 2) == 0 && room.Guards.Count == 0 ? 24 : 20;
                    if (quadrant == 2 && landing) dx = dy = 12;
                    int x = eastSide ? 60 - dx : dx, y = lower ? 60 - dy : dy;
                    int edgeX = eastSide ? right - 3 : left, edgeY = lower ? bottom - 3 : top;
                    int span = Math.Min(6 + random.Next(0, 4) * 2,
                        Math.Min(Math.Abs(x - edgeX), Math.Abs(y - edgeY)));
                    int sx = eastSide ? x : x - span + 4, sy = lower ? y - 1 : y - span + 1;
                    RoomTemplates.Ceiling(rock, eastSide ? 64-dx : 0, lower ? 64-dy : 0, dx, dy);
                    Piece(0xa0+quadrant, sx+(eastSide?1:0), lower ? (eastSide ? sy+span+3 : sy+5) : sy, span-5);
                    int across = Math.Abs(x-edgeX)-span, down = Math.Abs(y-edgeY)-span;
                    if (across > 0) Piece(lower ? 0x02 : 0x01, eastSide ? edgeX-across : edgeX+4, y, across/2);
                    if (down > 0) Piece(eastSide ? 0x62 : 0x61, x, lower ? edgeY-down : edgeY+4, down/2);
                    rock.Add(RoomObjectBytes.Make(2, quadrant, edgeX, y));
                    rock.Add(RoomObjectBytes.Make(2, quadrant, x, edgeY));
                    Piece(0x0d+quadrant, sx, quadrant is 0 or 3 ? sy+span-1 : sy, span-6);
                }
            }
            else
            {
                Piece(0x0d, left, top + nw - 1, nw - 6); Piece(0xa0, left, top, nw - 5);
                Piece(0x0e, left, bottom - sw - 3, sw - 6); Piece(0xa1, left, bottom - sw + 2, sw - 5);
                Piece(0x0f, right - ne + 1, top, ne - 6); Piece(0xa2, right - ne + 2, top, ne - 5);
                Piece(0x10, right - se + 1, bottom - 4, se - 6); Piece(0xa3, right - se + 2, bottom, se - 5);
            }

            // Inverted walls around solid rock islands, kept out of the central routes.
            var islands = new List<(int x, int y)>();
            void Island(int x, int y)
            {
                int r = random.Next(6, 9);
                islands.Add((x,y));
                Piece(0xa3, x-r, y-1, r-4); Piece(0xa1, x, y-r, r-4);
                Piece(0xa2, x-r, y, r-4); Piece(0xa0, x, y, r-4);
                Piece(0x10, x-r, y-2, r-6); Piece(0x0e, x, y-r-1, r-6);
                Piece(0x0f, x-r, y-1, r-6); Piece(0x0d, x, y+r-2, r-6);
            }
            if (style == 3)
            {
                bool flip = random.Next(2) == 1 || room.Prize != null;
                if (!landing || !flip) Island(flip ? 45 : 18, 18);
                Island(flip ? 18 : 45, 45);
                if (settings.Decor > 75) Island(flip ? 45 : 18, 45);
            }

            // The central lanes and both tiles in front of a chest stay clear.
            var debris = new Random(unchecked(settings.Seed + cell * 7919 + plan.Variation * 257));
            var taken = new List<(int x,int y)>();
            for (int i = 0; i < settings.Decor * 2; i++)
            {
                int x = debris.Next(left + 5, right - 5), y = debris.Next(top + 5, bottom - 5);
                if (style == 2)
                {
                    if (x is >= 29 and <= 33 || y is >= 29 and <= 33) continue;
                    if ((x is < 28 or > 34) && (y is < 28 or > 34)) continue;
                }
                else if (x is >= 26 and <= 36 || y is >= 26 and <= 36) continue;
                if (room.Prize != null && x is >= 18 and <= 25 && y is >= 17 and <= 25) continue;
                if (landing && x is >= 38 and <= 50 && y is >= 8 and <= 30) continue;
                if (x-left+y-top < nw+6 || right-x+y-top < ne+8 ||
                    x-left+bottom-y < sw+8 || right-x+bottom-y < se+10) continue;
                if (islands.Any(q => Math.Abs(x-q.x)+Math.Abs(y-q.y)<14)) continue;
                if (room.Guards.Any(g=>Math.Abs(g.X*2-x)<5 && Math.Abs(g.Y*2-y)<5)) continue;
                if (taken.Any(q=>Math.Abs(q.x-x)<5 && Math.Abs(q.y-y)<5)) continue;
                if (taken.Count >= (settings.Decor+7)/8) break;
                taken.Add((x,y));
                if (debris.Next(6) == 0) rock.Add(RoomObjectBytes.Make(3,0x2f,x,y));
                else Piece(0xbb, x, y);
            }
            room.Shape.Objects[0].InsertRange(0, rock);
            string name = room.Prize != null ? "Hidden cache" : room.Guards.Count > 0 ? "Den" :
                style == 2 ? "Narrows" : style == 3 ? "Rock islands" : "Grotto";
            rooms[cell] = room with { Name = cell == plan.Start ? "Cave mouth" : name };
        }
        return rooms;
    }
}
