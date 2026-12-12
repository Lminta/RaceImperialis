using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

internal static class TrafficSight
{
    public static bool IsClear(RenderMap map, Vector2 from, Vector2 to)
    {
        var displacement = to - from;
        var x = (int)MathF.Floor(from.X);
        var y = (int)MathF.Floor(from.Y);
        var endX = (int)MathF.Floor(to.X);
        var endY = (int)MathF.Floor(to.Y);
        var stepX = Math.Sign(displacement.X);
        var stepY = Math.Sign(displacement.Y);
        var intervalX = stepX == 0 ? float.PositiveInfinity : MathF.Abs(1 / displacement.X);
        var intervalY = stepY == 0 ? float.PositiveInfinity : MathF.Abs(1 / displacement.Y);
        var nextX = stepX == 0 ? intervalX : (stepX < 0 ? from.X - x : x + 1 - from.X) * intervalX;
        var nextY = stepY == 0 ? intervalY : (stepY < 0 ? from.Y - y : y + 1 - from.Y) * intervalY;

        while (!Blocked(x, y))
        {
            if (x == endX && y == endY) return true;
            if (x == endX) nextX = float.PositiveInfinity;
            if (y == endY) nextY = float.PositiveInfinity;
            if (MathF.Abs(nextX - nextY) < .00001f && (Blocked(x + stepX, y) || Blocked(x, y + stepY))) return false;
            if (nextX < nextY) { x += stepX; nextX += intervalX; }
            else { y += stepY; nextY += intervalY; }
        }
        return false;

        bool Blocked(int cellX, int cellY) => cellX < 0 || cellX >= map.Width || cellY < 0 || cellY >= map.Height ||
            (map.Cells[cellY * map.Width + cellX].Flags & RenderCellFlags.StopsRay) != 0;
    }
}
