using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CurtainCall.UI.SceneIntegration
{
    /// <summary>Animates the confirmed breakdown locally, using the result screen's unscaled display window.</summary>
    internal sealed class ResultsPointsView
    {
        static readonly Color Cream = new Color32(255, 237, 204, 255);
        static readonly Color Gold = new Color32(255, 204, 112, 255);
        static readonly Color Coral = new Color32(255, 157, 142, 255);
        static readonly Color Muted = new Color32(207, 178, 168, 255);
        static readonly Color Dark = new Color32(28, 17, 24, 255);
        static readonly Color Wine = new Color32(111, 25, 47, 255);
        static readonly Color RowDark = new Color32(52, 30, 36, 255);
        static readonly Color Line = new Color32(118, 80, 66, 255);
        static readonly Color[] MemberColors =
        {
            new Color32(255, 201, 115, 255), new Color32(255, 157, 160, 255),
            new Color32(163, 221, 197, 255), new Color32(185, 192, 245, 255)
        };
        static readonly string[] ColumnTitles = { "공연 포인트", "성공 보너스", "신체복구비", "수당 보전" };
        static readonly float[] ColumnCenters = { 432, 599, 766, 933 };
        static readonly float[] MarkerTop = { 110, 126, 145, 157 };
        const float RowTop = 216;
        const float RowHeight = 66;
        const float TrackLeft = 296;
        const float TrackWidth = 676;
        const float Width = 1260;

        sealed class Row
        {
            public ResultsTicketGraphic Ticket;
            public TextMeshProUGUI Label, Distance, Total, Marker;
            public readonly TextMeshProUGUI[] Components = new TextMeshProUGUI[4];
            public readonly long[] Changes = new long[4];
            public long TotalPoints;
        }

        public RectTransform Root { get; }
        readonly TMP_FontAsset font;
        readonly Row[] rows = new Row[4];
        readonly TextMeshProUGUI title, context, subtitle, course, countdown, teamIncome, teamTotal;
        readonly ResultsTicketGraphic titleTicket;
        readonly RectTransform footer;
        ResultsPointsTimeline timeline;
        int count;
        double startedAt;
        float leadTime, rowSeconds, teamSeconds;

        public ResultsPointsView(Transform parent, TMP_FontAsset font)
        {
            this.font = font;
            Root = Box(parent, "Performance Points", 0, 0, Width, 600);
            Root.anchorMin = Root.anchorMax = Root.pivot = new Vector2(.5f, .5f);
            Root.anchoredPosition = Vector2.zero;
            Ticket(Root, "Frame", 0, 0, Width, 600, Dark, Gold, 24, 2.5f, stretch: true);
            titleTicket = Ticket(Root, "Title Ticket", 403, 25, 454, 68, Wine, Gold, 17, 1.5f);
            title = Text(Root, "Outcome", 403, 25, 454, 68, 44, Cream);
            context = Text(Root, "Performance Day", 44, 36, 339, 46, 25, Gold, TextAlignmentOptions.MidlineLeft);
            subtitle = Text(Root, "Elapsed Time", 877, 36, 339, 46, 25, Cream, TextAlignmentOptions.MidlineRight);
            Bar(Root, "Header Divider", 44, 105, 1172, 2, Line);
            Text(Root, "Progress Heading", 44, 123, 226, 38, 25, Cream, TextAlignmentOptions.MidlineLeft).text = "도달 거리";
            Bar(Root, "Track", TrackLeft, 142, TrackWidth, 2, Line);
            for (int i = 0; i <= 4; i++)
                Bar(Root, "Track Tick", TrackLeft + TrackWidth * i / 4, 137, 2, 12, Gold);
            course = Text(Root, "Course", 1002, 123, 214, 38, 23, Muted, TextAlignmentOptions.MidlineRight);
            Ticket(Root, "Column Header", 44, 170, 1172, 38, Wine, default, 7, 0);
            Text(Root, "Member Header", 94, 170, 160, 38, 22, Cream, TextAlignmentOptions.MidlineLeft).text = "단원";
            Text(Root, "Distance Header", 256, 170, 88, 38, 22, Cream).text = "거리";
            for (int i = 0; i < ColumnTitles.Length; i++)
                Text(Root, ColumnTitles[i], ColumnCenters[i] - 78, 170, 156, 38, 22, Cream).text = ColumnTitles[i];
            Text(Root, "Total Header", 1035, 170, 153, 38, 22, Cream).text = "정산 점수";
            for (int i = 0; i < rows.Length; i++)
                rows[i] = CreateRow(i);
            footer = Box(Root, "Team Settlement", 44, 0, 1172, 90);
            Bar(footer, "Footer Divider", 0, 0, 1172, 2, Line);
            countdown = Text(footer, "Transition Countdown", 0, 29, 438, 36, 23, Muted, TextAlignmentOptions.MidlineLeft);
            Text(footer, "Team Total Label", 481, 12, 383, 34, 28, Cream, TextAlignmentOptions.MidlineRight).text = "팀 공연 포인트";
            teamIncome = Text(footer, "Performance Income", 481, 46, 383, 27, 21, Muted, TextAlignmentOptions.MidlineRight);
            Ticket(footer, "Team Total Ticket", 884, 10, 288, 65, Wine, Gold, 14, 2);
            teamTotal = Text(footer, "Team Total", 896, 10, 264, 65, 47, Gold);
        }

        public void Show(ResultsPresentation data, bool restart)
        {
            Root.gameObject.SetActive(true);
            countdown.text = data.Footer;
            if (!restart && count == data.Members.Count)
            {
                timeline = data.PointsTimeline.Value;
                return;
            }
            timeline = data.PointsTimeline.Value;
            count = data.Members.Count;
            title.text = data.Title;
            titleTicket.color = data.Outcome == ResultsOutcome.Failure ? RowDark : Wine;
            context.text = data.Context;
            subtitle.text = data.Subtitle;
            course.text = data.CourseLabel;
            footer.anchoredPosition = new Vector2(44, -(RowTop + count * RowHeight + 10));
            Root.sizeDelta = new Vector2(Width, RowTop + count * RowHeight + 100);
            for (int i = 0; i < rows.Length; i++)
            {
                Row row = rows[i];
                row.Ticket.gameObject.SetActive(i < count);
                row.Marker.gameObject.SetActive(false);
                if (i >= count) continue;
                var member = data.Members[i];
                row.Label.text = member.Label;
                row.Distance.text = member.DistanceLabel;
                row.Changes[0] = member.Points.Earned;
                row.Changes[1] = member.Points.Bonus;
                row.Changes[2] = -member.Points.Deduction;
                row.Changes[3] = member.Points.Allowance;
                row.TotalPoints = member.Points.Total;
                if (member.NormalizedProgress is float progress && float.IsFinite(progress))
                {
                    row.Marker.gameObject.SetActive(true);
                    row.Marker.rectTransform.anchoredPosition =
                        new Vector2(TrackLeft + TrackWidth * Mathf.Clamp01(progress) - 12, -MarkerTop[i]);
                }
            }
            startedAt = Time.unscaledTimeAsDouble;
            leadTime = timeline.DisplaySeconds * .04f;
            rowSeconds = Mathf.Min(1.2f, timeline.DisplaySeconds * .76f / count);
            teamSeconds = Mathf.Min(.65f, timeline.DisplaySeconds * .13f);
            Tick();
        }

        public void Tick()
        {
            float elapsed = Application.isPlaying ? (float)(Time.unscaledTimeAsDouble - startedAt) - leadTime : float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var row = rows[i];
                float progress = (elapsed - i * rowSeconds) / rowSeconds;
                bool active = progress >= 0 && progress < 1;
                row.Ticket.color = active ? Wine : RowDark;
                row.Ticket.SetOutline(active ? Gold : Line);
                long runningTotal = 0;
                for (int step = 0; step < row.Components.Length; step++)
                {
                    float stepProgress = Mathf.Clamp01(progress * row.Components.Length - step);
                    long change = Tween(row.Changes[step], stepProgress);
                    runningTotal += change;
                    var cell = row.Components[step];
                    cell.color = stepProgress <= 0 || row.Changes[step] == 0 ? Muted : step == 2 ? Coral : Gold;
                    Display(cell, stepProgress <= 0 ? "—" : Signed(change));
                }
                bool deducting = row.Changes[2] < 0 && progress >= .5f && progress < .75f;
                row.Total.color = progress < 0 ? Muted : deducting ? Coral : Gold;
                Display(row.Total, progress < 0 ? "—" : Number(progress >= 1 ? row.TotalPoints : runningTotal));
            }
            float teamProgress = Mathf.Clamp01((elapsed - count * rowSeconds) / teamSeconds);
            long added = Tween(timeline.Income, teamProgress);
            teamIncome.color = teamProgress > 0 ? Gold : Muted;
            Display(teamIncome, teamProgress > 0 ? "이번 공연 " + Signed(added) : "단원 정산 후 합산");
            Display(teamTotal, Number(timeline.PreviousTotal + added));
        }

        Row CreateRow(int index)
        {
            var row = new Row();
            row.Ticket = Ticket(Root, "Member " + (index + 1), 44, RowTop + index * RowHeight, 1172, 59, RowDark, Line, 9, 1);
            Transform parent = row.Ticket.transform;
            var memberColor = MemberColors[index];
            Ticket(parent, "Member Accent", 16, 16, 8, 27, memberColor, default, 3, 0);
            row.Label = Text(parent, "Member", 36, 0, 168, 59, 23, Cream, TextAlignmentOptions.MidlineLeft);
            row.Distance = Text(parent, "Distance", 208, 0, 96, 59, 24, Cream);
            Bar(parent, "Distance Divider", 305, 12, 1.5f, 35, Line);
            for (int i = 0; i < row.Components.Length; i++)
                row.Components[i] = Text(parent, ColumnTitles[i], ColumnCenters[i] - 122, 0, 156, 59, 30, Gold);
            Bar(parent, "Score Divider", 977, 12, 1.5f, 35, Line);
            row.Total = Text(parent, "Score", 994, 0, 153, 59, 36, Gold);
            row.Marker = Text(Root, "Distance Marker " + (index + 1), 0, 0, 24, 15, 15, memberColor);
            row.Marker.text = (index + 1).ToString();
            return row;
        }

        static long Tween(long value, float progress)
        {
            if (progress <= 0) return 0;
            if (progress >= 1) return value;
            // Decimal keeps large team totals in range even during interpolation.
            return (long)(value * (decimal)Mathf.SmoothStep(0, 1, progress));
        }

        static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
        static string Signed(long value) => value == 0 ? "0" : value < 0 ? "−" + Number(-value) : "+" + Number(value);
        static void Display(TMP_Text target, string text) { if (target.text != text) target.text = text; }

        TextMeshProUGUI Text(Transform parent, string name, float x, float y, float w, float h, float size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var text = Box(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .6f;
            text.fontSizeMax = size;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.richText = false;
            return text;
        }

        static void Bar(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var bar = Box(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            bar.color = color;
            bar.raycastTarget = false;
        }

        static ResultsTicketGraphic Ticket(Transform parent, string name, float x, float y, float w, float h,
            Color fill, Color outline, float cut, float border, bool stretch = false)
        {
            RectTransform rect = Box(parent, name, x, y, w, h);
            if (stretch)
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            var graphic = rect.gameObject.AddComponent<ResultsTicketGraphic>();
            graphic.Configure(fill, outline, cut, border);
            return graphic;
        }

        static RectTransform Box(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }
    }
}
