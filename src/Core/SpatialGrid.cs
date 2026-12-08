using System.Numerics;
using System.Runtime.CompilerServices;

namespace SwarmArena.Core;

/// <summary>
/// Uniformes Gitter, jeden Frame per Counting Sort neu aufgebaut (O(n), keine Allokationen).
/// Speichert nur Indizes in die vom Aufrufer gepflegten SoA-Arrays.
/// </summary>
public sealed class SpatialGrid
{
    public readonly float CellSize;
    public readonly int Cols, Rows;
    private readonly float _inv;
    private readonly int[] _cellStart;   // Länge Cols*Rows+1
    private readonly int[] _cellCursor;
    private int[] _items = new int[1024];
    private int[] _cellOf = new int[1024];

    public SpatialGrid(float worldWidth, float worldHeight, float cellSize)
    {
        CellSize = cellSize;
        _inv = 1f / cellSize;
        Cols = (int)MathF.Ceiling(worldWidth / cellSize) + 1;
        Rows = (int)MathF.Ceiling(worldHeight / cellSize) + 1;
        _cellStart = new int[Cols * Rows + 1];
        _cellCursor = new int[Cols * Rows];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CellX(float x) => Math.Clamp((int)(x * _inv), 0, Cols - 1);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CellY(float y) => Math.Clamp((int)(y * _inv), 0, Rows - 1);

    public void Build(ReadOnlySpan<Vector2> positions)
    {
        int n = positions.Length;
        if (_items.Length < n) { _items = new int[n * 2]; _cellOf = new int[n * 2]; }

        Array.Clear(_cellStart);
        for (int i = 0; i < n; i++)
        {
            int c = CellY(positions[i].Y) * Cols + CellX(positions[i].X);
            _cellOf[i] = c;
            _cellStart[c + 1]++;
        }
        for (int c = 0; c < Cols * Rows; c++)
        {
            _cellStart[c + 1] += _cellStart[c];
            _cellCursor[c] = _cellStart[c];
        }
        for (int i = 0; i < n; i++)
            _items[_cellCursor[_cellOf[i]]++] = i;
    }

    /// <summary>Slot-Bereich [start, end) einer Zelle in der sortierten Reihenfolge.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (int Start, int End) Range(int cx, int cy)
    {
        int c = cy * Cols + cx;
        return (_cellStart[c], _cellStart[c + 1]);
    }

    /// <summary>Slot → Original-Index. Slots sind nach Zellen sortiert (cache-freundlich).</summary>
    public ReadOnlySpan<int> Items => _items;

    /// <summary>Indizes aller Elemente in einer Zelle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<int> Cell(int cx, int cy)
    {
        int c = cy * Cols + cx;
        return new ReadOnlySpan<int>(_items, _cellStart[c], _cellStart[c + 1] - _cellStart[c]);
    }
}
