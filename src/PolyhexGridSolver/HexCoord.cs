using System.Numerics;

namespace PolyhexGridSolver;

/// <summary>
/// Axial hexagonal coordinate (q, r) using flat-top/flat-bottom hex orientation around (0, 0).
/// </summary>
public readonly record struct HexCoord(int Q, int R)
{
    public static readonly HexCoord Zero = new(0, 0);
    public const int DefaultEngineThrustDirection = 1; // South flat edge (propels North/upward)
    public const int DefaultThrustHeading = 3; // 90 deg South across 12-heading compass (propels North)

    // Flat-top 6 edge directions clockwise starting from Southeast (+30 deg normal, +60 deg per step)
    public static readonly HexCoord[] Directions =
    {
        new(1, 0),   // 0: Southeast (+30 deg)
        new(0, 1),   // 1: South (+90 deg, flat bottom edge)
        new(-1, 1),  // 2: Southwest (+150 deg)
        new(-1, 0),  // 3: Northwest (+210 deg)
        new(0, -1),  // 4: North (+270 deg, flat top edge)
        new(1, -1)   // 5: Northeast (+330 deg)
    };

    public static readonly string[] DirectionNames =
    {
        "Southeast",
        "South",
        "Southwest",
        "Northwest",
        "North",
        "Northeast"
    };

    // 12 thrust headings (30 deg steps clockwise from East = 0 deg): even = corners, odd = flat edges
    public static readonly string[] ThrustHeadingNames =
    {
        "East",
        "Southeast",
        "South-SE",
        "South",
        "South-SW",
        "Southwest",
        "West",
        "Northwest",
        "North-NW",
        "North",
        "North-NE",
        "Northeast"
    };

    public static readonly string[] ThrustHeadingShort =
    {
        "E", "SE", "SSE", "S", "SSW", "SW", "W", "NW", "NNW", "N", "NNE", "NE"
    };

    public static float ThrustHeadingToAngleRad(int heading)
    {
        int h = ((heading % 12) + 12) % 12;
        return h * (MathF.PI / 6f);
    }

    public static bool IsThrustHeadingOpen(HashSet<HexCoord> hull, HexCoord cell, int heading)
    {
        int h = ((heading % 12) + 12) % 12;
        if ((h & 1) == 1)
        {
            // Odd heading = flat edge outward normal
            int edgeDir = (h - 1) / 2;
            return !hull.Contains(cell.Neighbor(edgeDir));
        }

        // Even heading = vertex corner between two adjacent edges; open only when both flanking faces are exposed
        int vertexIdx = h / 2;
        int edgeBefore = (vertexIdx + 5) % 6;
        int edgeAfter = vertexIdx;
        return !hull.Contains(cell.Neighbor(edgeBefore)) && !hull.Contains(cell.Neighbor(edgeAfter));
    }

    public HexCoord Neighbor(int dir)
    {
        int d = ((dir % 6) + 6) % 6;
        var step = Directions[d];
        return new HexCoord(Q + step.Q, R + step.R);
    }

    public IEnumerable<HexCoord> Neighbors()
    {
        for (int i = 0; i < 6; i++)
        {
            var d = Directions[i];
            yield return new HexCoord(Q + d.Q, R + d.R);
        }
    }

    public HexCoord RotateCW(int steps)
    {
        int s = ((steps % 6) + 6) % 6;
        int q = Q;
        int r = R;
        for (int i = 0; i < s; i++)
        {
            int nextQ = -r;
            int nextR = q + r;
            q = nextQ;
            r = nextR;
        }
        return new HexCoord(q, r);
    }

    public static int Distance(HexCoord a, HexCoord b)
    {
        int dq = a.Q - b.Q;
        int dr = a.R - b.R;
        int ds = (-a.Q - a.R) - (-b.Q - b.R);
        return (Math.Abs(dq) + Math.Abs(dr) + Math.Abs(ds)) / 2;
    }

    public static HexCoord MirrorHorizontal(HexCoord h) => new(-h.Q, h.R + h.Q);

    public Vector2 ToPixel(Vector2 origin, float hexSize) => ToPixel(origin, hexSize, 0f);

    public Vector2 ToPixel(Vector2 origin, float hexSize, float rotationRad)
    {
        const float sqrt3 = 1.7320508f;
        float ux = hexSize * 1.5f * Q;
        float uy = hexSize * sqrt3 * (R + Q * 0.5f);
        if (MathF.Abs(rotationRad) < 1e-6f)
        {
            return new Vector2(origin.X + ux, origin.Y + uy);
        }

        float cosA = MathF.Cos(rotationRad);
        float sinA = MathF.Sin(rotationRad);
        return new Vector2(
            origin.X + ux * cosA - uy * sinA,
            origin.Y + ux * sinA + uy * cosA);
    }

    public static HexCoord FromPixel(Vector2 origin, float hexSize, Vector2 pos) =>
        FromPixel(origin, hexSize, pos, 0f);

    public static HexCoord FromPixel(Vector2 origin, float hexSize, Vector2 pos, float rotationRad)
    {
        const float sqrt3 = 1.7320508f;
        float dx = pos.X - origin.X;
        float dy = pos.Y - origin.Y;
        float ux = dx;
        float uy = dy;
        if (MathF.Abs(rotationRad) >= 1e-6f)
        {
            float cosA = MathF.Cos(rotationRad);
            float sinA = MathF.Sin(rotationRad);
            ux = dx * cosA + dy * sinA;
            uy = -dx * sinA + dy * cosA;
        }

        float fq = (2f / 3f * ux) / hexSize;
        float fr = (-1f / 3f * ux + sqrt3 / 3f * uy) / hexSize;
        return CubeRound(fq, fr);
    }

    public static float DirectionToAngleRad(int dir)
    {
        int d = ((dir % 6) + 6) % 6;
        return (d * 60f + 30f) * (MathF.PI / 180f);
    }

    private static HexCoord CubeRound(float fq, float fr)
    {
        float fs = -fq - fr;
        int rq = (int)MathF.Round(fq);
        int rr = (int)MathF.Round(fr);
        int rs = (int)MathF.Round(fs);

        float qDiff = MathF.Abs(rq - fq);
        float rDiff = MathF.Abs(rr - fr);
        float sDiff = MathF.Abs(rs - fs);

        if (qDiff > rDiff && qDiff > sDiff)
        {
            rq = -rr - rs;
        }
        else if (rDiff > sDiff)
        {
            rr = -rq - rs;
        }

        return new HexCoord(rq, rr);
    }

    public override string ToString() => $"({Q},{R})";
}
