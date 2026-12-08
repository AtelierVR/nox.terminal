using System.Collections.Generic;
using UnityEngine;

namespace Nox.Terminal.Emulation {
	/// <summary>
	/// The grid of a terminal: <see cref="Columns"/> x <see cref="Rows"/> cells, the cursor that walks it and
	/// the pen (colours and attributes) the incoming characters are written with. The lines that leave the top
	/// are kept in a scrollback, which <see cref="ScrollOffset"/> walks back through.
	/// </summary>
	internal sealed class TerminalBuffer {
		/// <summary>Lines kept above the grid, the oldest dropped first.</summary>
		public const int MAX_SCROLLBACK = 1000;

		public Color32 DefaultFore { get; private set; }
		public Color32 DefaultBack { get; private set; }

		public int Columns { get; private set; }
		public int Rows { get; private set; }

		public int CursorColumn;
		public int CursorRow;

		/// <summary>Bumped on every change of the grid, the view renders on it.</summary>
		public int Version;

		/// <summary>Number of lines that left the top, so a writer can follow its own line up.</summary>
		public int ScrollCount;

		/// <summary>How many lines of the scrollback are shown above the grid: 0 is the live terminal.</summary>
		public int ScrollOffset;

		public int ScrollbackCount
			=> _scrollback.Count;

		public Color32 Fore;
		public Color32 Back;
		public TerminalAttributes Attributes;

		private readonly List<TerminalCell[]> _scrollback = new();
		private TerminalCell[] _cells;
		private bool _wrapPending;

		public TerminalBuffer(int columns, int rows, Color32 fore, Color32 back) {
			DefaultFore = fore;
			DefaultBack = back;

			Fore = fore;
			Back = back;

			Columns = Mathf.Max(1, columns);
			Rows    = Mathf.Max(1, rows);
			_cells  = new TerminalCell[Columns * Rows];

			Reset();
		}

		/// <summary>Cell of what is on screen: the scrollback first, then the live grid.</summary>
		public TerminalCell Cell(int column, int row) {
			if (row < ScrollOffset) {
				var index = _scrollback.Count - ScrollOffset + row;

				return index >= 0 && index < _scrollback.Count
					? _scrollback[index][column]
					: Blank();
			}

			return _cells[(row - ScrollOffset) * Columns + column];
		}

		/// <summary>Number of lines the scrollback can show, the ones it holds above the grid.</summary>
		public int ScrollLines
			=> _scrollback.Count;

		/// <summary>Moves the view through the scrollback, 0 being the live terminal.</summary>
		public void Scroll(int lines) {
			var next = Mathf.Clamp(ScrollOffset + lines, 0, _scrollback.Count);

			if (next == ScrollOffset)
				return;

			ScrollOffset = next;
			Version++;
		}

		public void ResetPen() {
			Fore       = DefaultFore;
			Back       = DefaultBack;
			Attributes = TerminalAttributes.None;
		}

		public void Reset() {
			ResetPen();
			ClearCells(0, _cells.Length);

			_scrollback.Clear();
			ScrollOffset = 0;

			CursorColumn = 0;
			CursorRow    = 0;
			_wrapPending = false;
			Version++;
		}

		public void Resize(int columns, int rows) {
			columns = Mathf.Max(1, columns);
			rows    = Mathf.Max(1, rows);

			if (columns == Columns && rows == Rows)
				return;

			var previous   = _cells;
			var previousRows    = Rows;
			var previousColumns = Columns;

			Columns = columns;
			Rows    = rows;
			_cells  = new TerminalCell[columns * rows];

			ClearCells(0, _cells.Length);

			// The bottom of the terminal is what a resize keeps: the oldest lines of the top are dropped.
			var keptRows = Mathf.Min(previousRows, rows);

			for (var row = 0; row < keptRows; row++) {
				var from = row + previousRows - keptRows;
				var to   = row + rows - keptRows;
				var kept = Mathf.Min(previousColumns, columns);

				for (var column = 0; column < kept; column++)
					_cells[to * Columns + column] = previous[from * previousColumns + column];
			}

			ReflowScrollback(previousColumns);

			CursorColumn = Mathf.Clamp(CursorColumn, 0, Columns - 1);
			CursorRow    = Mathf.Clamp(CursorRow, 0, Rows - 1);
			ScrollOffset = Mathf.Clamp(ScrollOffset, 0, _scrollback.Count);
			_wrapPending = false;
			Version++;
		}

		/// <summary>Fits the lines of the scrollback to the new width, keeping their left part.</summary>
		private void ReflowScrollback(int previousColumns) {
			if (previousColumns == Columns)
				return;

			var kept = Mathf.Min(previousColumns, Columns);

			for (var index = 0; index < _scrollback.Count; index++) {
				var line = new TerminalCell[Columns];

				for (var column = 0; column < Columns; column++)
					line[column] = column < kept ? _scrollback[index][column] : Blank();

				_scrollback[index] = line;
			}
		}

		public void SetCursor(int column, int row) {
			CursorColumn = Mathf.Clamp(column, 0, Columns - 1);
			CursorRow    = Mathf.Clamp(row, 0, Rows - 1);
			_wrapPending = false;
			Version++;
		}

		public void MoveCursor(int dx, int dy)
			=> SetCursor(CursorColumn + dx, CursorRow + dy);

		public void Put(char glyph) {
			ScrollOffset = 0;

			if (_wrapPending) {
				CursorColumn = 0;
				NewLine();
				_wrapPending = false;
			}

			_cells[CursorRow * Columns + CursorColumn] = new TerminalCell {
				Glyph      = glyph,
				Fore       = Fore,
				Back       = Back,
				Attributes = Attributes
			};

			Version++;

			if (CursorColumn + 1 >= Columns) {
				CursorColumn = Columns - 1;
				_wrapPending = true;
			} else
				CursorColumn++;
		}

		public void CarriageReturn() {
			CursorColumn = 0;
			_wrapPending = false;
			Version++;
		}

		public void NewLine() {
			_wrapPending = false;

			if (CursorRow + 1 < Rows) {
				CursorRow++;
				Version++;
				return;
			}

			ScrollUp();
		}

		public void Backspace() {
			_wrapPending = false;

			if (CursorColumn > 0) {
				CursorColumn--;
				Version++;
			}
		}

		public void Tab(int size = 8) {
			var next = (CursorColumn / size + 1) * size;

			CursorColumn = Mathf.Min(next, Columns - 1);
			_wrapPending = false;
			Version++;
		}

		public void ScrollUp() {
			var line = new TerminalCell[Columns];

			System.Array.Copy(_cells, 0, line, 0, Columns);
			_scrollback.Add(line);

			if (_scrollback.Count > MAX_SCROLLBACK)
				_scrollback.RemoveRange(0, _scrollback.Count - MAX_SCROLLBACK);

			var length = (Rows - 1) * Columns;

			if (length > 0)
				System.Array.Copy(_cells, Columns, _cells, 0, length);

			ClearCells(length, Columns);

			ScrollCount++;
			Version++;
		}

		/// <summary><paramref name="mode"/> 0: cursor to the end, 1: start to the cursor, 2: the whole line.</summary>
		public void EraseInLine(int mode) {
			var row   = CursorRow * Columns;
			var from  = mode == 1 ? 0 : mode == 2 ? 0 : CursorColumn;
			var count = mode == 1 ? CursorColumn + 1 : mode == 2 ? Columns : Columns - CursorColumn;

			ClearCells(row + from, count);
			Version++;
		}

		/// <summary><paramref name="mode"/> 0: cursor to the end, 1: start to the cursor, 2: the whole screen.</summary>
		public void EraseInDisplay(int mode) {
			switch (mode) {
				case 0:
					ClearCells(CursorRow * Columns + CursorColumn, _cells.Length - (CursorRow * Columns + CursorColumn));
					break;
				case 1:
					ClearCells(0, CursorRow * Columns + CursorColumn + 1);
					break;
				default:
					ClearCells(0, _cells.Length);
					break;
			}

			_wrapPending = false;
			Version++;
		}

		/// <summary>An empty cell, with the colours of the terminal.</summary>
		private TerminalCell Blank()
			=> new() {
				Glyph      = ' ',
				Fore       = DefaultFore,
				Back       = DefaultBack,
				Attributes = TerminalAttributes.None
			};

		/// <summary>
		/// Replaces the colours of the terminal: every cell drawn with the previous defaults follows them, in
		/// the grid and in the scrollback, so the whole screen changes without losing a line.
		/// </summary>
		public void SetDefaults(Color32 fore, Color32 back) {
			var previousFore = DefaultFore;
			var previousBack = DefaultBack;

			DefaultFore = fore;
			DefaultBack = back;

			Recolor(_cells, previousFore, previousBack);

			foreach (var line in _scrollback)
				Recolor(line, previousFore, previousBack);

			Fore       = fore;
			Back       = back;
			Attributes = TerminalAttributes.None;
			Version++;
		}

		private void Recolor(TerminalCell[] cells, Color32 previousFore, Color32 previousBack) {
			for (var index = 0; index < cells.Length; index++) {
				if (Same(cells[index].Fore, previousFore))
					cells[index].Fore = DefaultFore;

				if (Same(cells[index].Back, previousBack))
					cells[index].Back = DefaultBack;
			}
		}

		private static bool Same(Color32 left, Color32 right)
			=> left.r == right.r && left.g == right.g && left.b == right.b && left.a == right.a;

		/// <summary>Blanks the cells with the default background, leaving the pen untouched.</summary>
		private void ClearCells(int from, int count) {
			var blank = Blank();

			for (var i = from; i < from + count && i < _cells.Length; i++)
				_cells[i] = blank;
		}
	}
}
