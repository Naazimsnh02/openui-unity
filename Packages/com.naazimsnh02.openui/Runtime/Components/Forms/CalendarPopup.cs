using System;
using System.Collections.Generic;
using System.Globalization;
using OpenUI.Lang;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenUI.Components.Forms
{
    /// <summary>
    /// A month grid for picking one date or a range (UI Toolkit has no date picker). Header with
    /// previous and next month, weekday row, and 6 x 7 day cells built once and updated in place.
    /// Keyboard: arrows move by day and week, Page Up/Down by month, Enter or Space picks.
    /// </summary>
    public sealed class CalendarPopup : VisualElement
    {
        public const string UssClassName = "oui-calendar";

        private static readonly string[] WeekdayNames = { "Su", "Mo", "Tu", "We", "Th", "Fr", "Sa" };

        private readonly Label _title;
        private readonly Label[] _cells = new Label[42];
        private readonly DateTime[] _cellDates = new DateTime[42];
        private DateTime _month;
        private DateTime _cursor;

        public CalendarPopup(bool range, DateTime? start, DateTime? end, DateTime? today = null)
        {
            AddToClassList(UssClassName);
            focusable = true;
            IsRange = range;
            Start = start.HasValue ? Clamp(start.Value) : (DateTime?)null;
            End = end.HasValue ? Clamp(end.Value) : (DateTime?)null;
            Today = Clamp(today ?? DateTime.Today);
            _cursor = Start ?? Today;
            _month = new DateTime(_cursor.Year, _cursor.Month, 1);

            var header = new VisualElement();
            header.AddToClassList("oui-calendar__header");
            header.Add(NavButton("left", -1));
            _title = FormUi.Text("oui-calendar__title");
            header.Add(_title);
            header.Add(NavButton("right", 1));
            Add(header);

            var weekdays = new VisualElement();
            weekdays.AddToClassList("oui-calendar__row");
            foreach (var n in WeekdayNames) weekdays.Add(FormUi.Text("oui-calendar__weekday", n));
            Add(weekdays);

            for (int r = 0; r < 6; r++)
            {
                var row = new VisualElement();
                row.AddToClassList("oui-calendar__row");
                for (int c = 0; c < 7; c++)
                {
                    int index = r * 7 + c;
                    var cell = FormUi.Text("oui-calendar__day");
                    cell.AddManipulator(new Clickable(() => Pick(_cellDates[index])));
                    _cells[index] = cell;
                    row.Add(cell);
                }
                Add(row);
            }

            RegisterCallback<KeyDownEvent>(OnKey);
            Refresh();
        }

        public bool IsRange { get; }
        public DateTime? Start { get; private set; }
        public DateTime? End { get; private set; }
        public DateTime Today { get; }

        /// <summary>First day of the month shown.</summary>
        public DateTime Month => _month;

        /// <summary>"February 2025".</summary>
        public string Title => _title.text;

        /// <summary>Raised after each pick with (start, end); <c>complete</c> is true for a single date or a finished range.</summary>
        public event Action<DateTime?, DateTime?, bool> Picked;

        public void ShowMonth(int delta)
        {
            _month = Clamp(_month.AddMonths(Math.Max(-12 * 400, Math.Min(12 * 400, delta))));
            _month = new DateTime(_month.Year, _month.Month, 1);
            Refresh();
        }

        /// <summary>Picks a day as a click would. In range mode the first pick starts the range, the second ends it.</summary>
        public void Pick(DateTime date)
        {
            date = Clamp(date);
            _cursor = date;
            bool complete;
            if (!IsRange)
            {
                Start = date;
                End = null;
                complete = true;
            }
            else if (Start == null || End != null)
            {
                Start = date;
                End = null;
                complete = false;
            }
            else
            {
                if (date < Start.Value)
                {
                    End = Start;
                    Start = date;
                }
                else End = date;
                complete = true;
            }
            if (date.Year != _month.Year || date.Month != _month.Month) _month = new DateTime(date.Year, date.Month, 1);
            Refresh();
            Picked?.Invoke(Start, End, complete);
        }

        private VisualElement NavButton(string direction, int delta)
        {
            var b = new VisualElement();
            b.AddToClassList("oui-calendar__nav");
            b.Add(FormUi.Chevron(direction));
            b.AddManipulator(new Clickable(() => ShowMonth(delta)));
            return b;
        }

        private void OnKey(KeyDownEvent e)
        {
            int days = 0;
            switch (e.keyCode)
            {
                case KeyCode.LeftArrow: days = -1; break;
                case KeyCode.RightArrow: days = 1; break;
                case KeyCode.UpArrow: days = -7; break;
                case KeyCode.DownArrow: days = 7; break;
                case KeyCode.PageUp: _cursor = Clamp(_cursor.AddMonths(-1)); break;
                case KeyCode.PageDown: _cursor = Clamp(_cursor.AddMonths(1)); break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.Space:
                    Pick(_cursor);
                    e.StopPropagation();
                    return;
                default: return;
            }
            _cursor = Clamp(_cursor.AddDays(days));
            _month = new DateTime(_cursor.Year, _cursor.Month, 1);
            Refresh();
            e.StopPropagation();
        }

        private void Refresh()
        {
            FormUi.SetText(_title, _month.ToString("MMMM yyyy", CultureInfo.InvariantCulture));
            var first = _month.AddDays(-(int)_month.DayOfWeek);
            DateTime? lo = Start, hi = End;
            for (int i = 0; i < 42; i++)
            {
                var d = first.AddDays(i);
                _cellDates[i] = d;
                var cell = _cells[i];
                FormUi.SetText(cell, d.Day.ToString(CultureInfo.InvariantCulture));
                bool selected = (lo.HasValue && d == lo.Value) || (hi.HasValue && d == hi.Value);
                bool inRange = lo.HasValue && hi.HasValue && d > lo.Value && d < hi.Value;
                cell.EnableInClassList("oui-calendar__day--outside", d.Month != _month.Month);
                cell.EnableInClassList("oui-calendar__day--today", d == Today);
                cell.EnableInClassList("oui-calendar__day--selected", selected);
                cell.EnableInClassList("oui-calendar__day--in-range", inRange);
                cell.EnableInClassList("oui-calendar__day--range-start", IsRange && hi.HasValue && lo.HasValue && d == lo.Value);
                cell.EnableInClassList("oui-calendar__day--range-end", IsRange && hi.HasValue && d == hi.Value);
                cell.EnableInClassList("oui-calendar__day--cursor", d == _cursor);
            }
        }

        // ---- Date values -------------------------------------------------------------------------

        /// <summary>Earliest date the calendar shows (keeps grid arithmetic far from DateTime.MinValue).</summary>
        public static readonly DateTime MinDate = new DateTime(1900, 1, 1);

        /// <summary>Latest date the calendar shows (keeps grid arithmetic far from DateTime.MaxValue).</summary>
        public static readonly DateTime MaxDate = new DateTime(2200, 12, 31);

        /// <summary>The date part, limited to <see cref="MinDate"/>..<see cref="MaxDate"/>.</summary>
        public static DateTime Clamp(DateTime d) => d.Date < MinDate ? MinDate : d.Date > MaxDate ? MaxDate : d.Date;

        /// <summary>Dates are stored as ISO "yyyy-MM-dd" strings.</summary>
        public static string Format(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>Reads "yyyy-MM-dd" or an ISO timestamp (the date part is used).</summary>
        public static DateTime? ParseDate(object value)
        {
            if (!(value is string s)) return null;
            s = s.Trim();
            if (s.Length >= 10 && DateTime.TryParseExact(s.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return Clamp(d);
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out d)) return Clamp(d);
            return null;
        }

        /// <summary>A range value: <c>{from, to}</c>, or a list <c>[from, to]</c>.</summary>
        public static (DateTime? from, DateTime? to) ParseRange(object value)
        {
            switch (value)
            {
                case OuiObject o: return (ParseDate(o["from"]), ParseDate(o["to"]));
                case OuiList l: return (l.Count > 0 ? ParseDate(l[0]) : null, l.Count > 1 ? ParseDate(l[1]) : null);
                default: return (ParseDate(value), null);
            }
        }

        /// <summary>"Feb 11, 2025".</summary>
        public static string Display(DateTime d) => d.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

        /// <summary>"Feb 11 – Feb 20, 2025" (years shown on both sides when they differ).</summary>
        public static string DisplayRange(DateTime? from, DateTime? to)
        {
            if (from == null) return null;
            if (to == null) return Display(from.Value) + " – …";
            var f = from.Value;
            var t = to.Value;
            var left = f.Year == t.Year ? f.ToString("MMM d", CultureInfo.InvariantCulture) : Display(f);
            return left + " – " + Display(t);
        }

        internal static IEnumerable<Label> CellsForTests(CalendarPopup c) => c._cells;
    }
}
