// =========================================================================================
// Tool Name:    icPA - Bar Inspector
// Class:        icPABarInspector
// Category:     Indicator
// Version:      1.3.0
// Platform:     NinjaTrader 8.0+
// Author:       Istvan Cebrian
// Brand:        icPriceAction
// Website:      https://icpriceaction.com
// Repository:   https://github.com/icPriceAction/bar-inspector
// YouTube:      https://youtube.com/@icPriceAction
// Support:      https://buymeacoffee.com/icpriceaction
//
// License:      Free for personal trading use. Commercial resale, redistribution,
//               or repackaging is strictly prohibited. See LICENSE in official repository.
//
// Description:  Replaces NinjaTrader's middle-click mini Data Box with a data box for the bar under
//               the mouse: bar data and anatomy, risk at your sizing (off, fixed contracts or ATR
//               brackets) and context (ATR, moving-average distance). Boxes can be pinned and moved.
//
// Changelog:
//   v1.3.0 (2026-12-16) - Bar, Risk and Context sections can each be switched off; PATS heading renamed Risk.
//                         Bar size moved to the Bar section, in ticks and points; optional bar anatomy rows
//                         (body, wicks, close in range); relative volume on the Volume row.
//                         Sizing mode: Off, Fixed contracts or Brackets; bracket row now shows PT and SL.
//                         Optional round-trip commission per contract added to the risk rows.
//                         Context section: ATR, bar size vs ATR, distance to EMA, SMA or WMA.
//                         Custom theme with 12 colour settings; font family, 12h/24h time and date format.
//                         Pinned boxes can be dragged (double-click resets); Ctrl + Shift + middle-click
//                         clears all pins.
//   v1.2.1 (2026-12-15) - Initial public release. Cleaned and optimized by icPriceAction.
//                         SharpDX resources now created in OnRenderTargetChanged, never in OnRender.
//                         Box content cached once a bar has closed; no per-frame allocations.
//                         Safer cleanup when the indicator is removed; settings regrouped with descriptions.
//   v1.2.0 (2026-12-06) - Pinning moved to Ctrl + middle-click, which also unpins; left button no longer
//                         used, so Ctrl + left-drag moves the chart again. Box only opens with the mouse
//                         on the bar (between its high and low). "Pin key" setting removed.
//   v1.1.0 (2026-12-05) - Defaults changed to middle-click trigger, font size 15 and opacity 95.
//                         Moved into the icPA folder.
//   v1.0.1 (2026-12-05) - Compile fixes for the render override, namespace and text wrapping.
//   v1.0.0 (2026-12-05) - First build: PATS data box on middle-click or hover, ATR-based B1-B4 bracket
//                         with risk at sizing, EMA distance, pinned boxes, Light/Dark/Auto themes.
// =========================================================================================

#region Using declarations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.Xml.Serialization;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.NinjaScript;
using D2D = SharpDX.Direct2D1;
using DW = SharpDX.DirectWrite;
using WMedia = System.Windows.Media;
#endregion

namespace NinjaTrader.NinjaScript.Indicators.icPA
{
	public class icPABarInspector : Indicator
	{
		public enum BarInspectorTrigger { Hover, MiddleClick }
		public enum BarInspectorTheme { Auto, Light, Dark, Custom }
		public enum BarInspectorSizing { Off, FixedContracts, Brackets }
		public enum BarInspectorMaType { EMA, SMA, WMA }
		public enum BarInspectorTimeFormat { Hours24, Hours12 }
		public enum BarInspectorDateFormat { MonthDayYear, DayMonthYear, YearMonthDay }

		#region Private types

		private class Row
		{
			public string Label;
			public string Value;
			public bool IsSection;
			public int Pill = -1; // -1 none, 0..3 = B1..B4, 4 = NB
		}

		private class BoxContent
		{
			public string Header;
			public readonly List<Row> Rows = new List<Row>();
		}

		private class PinnedBox
		{
			public int BarIndex;
			public float OffsetX, OffsetY; // user drag offset from the default position
			public float DefaultX, DefaultY;
			public SharpDX.RectangleF LastRect;
			public bool HasRect;

			public bool HasClose;
			public SharpDX.RectangleF CloseRect;

			// Cached content: a closed bar never changes, so it is built once.
			public BoxContent Content;
			public SharpDX.Size2F Size;
			public bool IsFinal;
		}

		private class ThemeBrushes
		{
			public D2D.SolidColorBrush Bg, Border, Label, Value, Section, Line, PillText;
			public readonly D2D.SolidColorBrush[] Pills = new D2D.SolidColorBrush[5];

			public void Dispose()
			{
				DisposeOne(ref Bg);
				DisposeOne(ref Border);
				DisposeOne(ref Label);
				DisposeOne(ref Value);
				DisposeOne(ref Section);
				DisposeOne(ref Line);
				DisposeOne(ref PillText);
				for (int i = 0; i < Pills.Length; i++)
					DisposeOne(ref Pills[i]);
			}
		}

		#endregion

		#region Fields

		private ATR atr;
		private Indicator ma;

		private NinjaTrader.Gui.Chart.ChartControl attachedControl;
		private NinjaTrader.Gui.Chart.ChartPanel attachedPanel;
		private bool eventsAttached;
		private volatile bool isTerminated;
		private DispatcherTimer hoverTimer;

		private System.Windows.Point mousePx;   // last mouse position, device pixels, panel-relative
		private System.Windows.Point anchorPx;  // where the live box is anchored
		private int hoverIdx = -1;
		private bool hoverVisible;
		private bool middleHeld;
		private int middleIdx = -1;
		private bool pinnedThisPress;          // a pin action already happened during this middle press
		private ChartScale lastScale;          // price scale from the last render, for the bar hit test
		private const float HitTolerancePx = 3f;

		private readonly List<PinnedBox> pins = new List<PinnedBox>();
		private readonly List<SharpDX.RectangleF> placedRects = new List<SharpDX.RectangleF>();

		// Dragging a pinned box
		private PinnedBox dragPin;
		private System.Windows.Point dragStartPx;
		private float dragStartOffsetX, dragStartOffsetY;

		// Live box cache
		private BoxContent liveContent;
		private SharpDX.Size2F liveSize;
		private int liveContentIdx = -1;
		private bool liveIsFinal;

		// SharpDX resources: created in OnRenderTargetChanged, never in OnRender
		private ThemeBrushes lightBrushes, darkBrushes, customBrushes;
		private DW.TextFormat fmtBody, fmtHeader, fmtSection;

		// Layout
		private const float Pad = 9f;
		private const float ColGap = 18f;
		private const float PillPad = 6f;
		private float RowH { get { return FontSize * 1.6f; } }
		private float SectionH { get { return FontSize * 1.75f; } }
		private float HeaderH { get { return (FontSize + 1) * 1.7f; } }

		#endregion

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Name = "icPA - Bar Inspector";
				Description =
					"Shows a PATS data box for the bar under the mouse: OHLC, volume, duration, bar size, risk if signal, "
					+ "ATR-based bracket with risk at sizing, and distance to the EMA. Hold the middle mouse button on a bar "
					+ "(replaces NinjaTrader's mini Data Box) or use hover mode; Ctrl + middle-click pins or unpins a box.\r\n\n"
					+ "Developed by Istvan Cebrian | https://icpriceaction.com\n"
					+ "Support this free tool: https://buymeacoffee.com/icpriceaction";
				Calculate = Calculate.OnPriceChange;
				IsOverlay = true;
				DisplayInDataBox = false;
				DrawOnPricePanel = true;
				PaintPriceMarkers = false;
				IsSuspendedWhileInactive = true;

				Trigger = BarInspectorTrigger.MiddleClick;
				HoverDelaySeconds = 3.0;
				EnablePinning = true;

				ShowBarSection = true;
				ShowBarAnatomy = true;
				ShowRiskSection = true;
				ShowContextSection = true;
				Sizing = BarInspectorSizing.Brackets;
				FixedContracts = 1;
				CommissionPerContract = 0.0;

				AtrPeriod = 14;
				MaType = BarInspectorMaType.EMA;
				EmaPeriod = 21;
				RelVolumeLookback = 20;
				SignalExtraTicks = 2;

				B1ProfitTicks = 4;  B1StopTicks = 8;  B1Contracts = 3;
				B2ProfitTicks = 6;  B2StopTicks = 12; B2Contracts = 2;
				B3ProfitTicks = 8;  B3StopTicks = 16; B3Contracts = 1;
				B4ProfitTicks = 10; B4StopTicks = 20; B4Contracts = 1;

				Theme = BarInspectorTheme.Auto;
				FontFamilyName = "Segoe UI";
				FontSize = 15;
				BoxOpacity = 95;
				TimeFormat = BarInspectorTimeFormat.Hours24;
				DateFormat = BarInspectorDateFormat.MonthDayYear;

				// Custom theme defaults match the Light theme
				CustomBackground = MakeBrush(255, 0xFA, 0xF8, 0xF5);
				CustomBorder = MakeBrush(255, 0xD9, 0xD4, 0xCC);
				CustomLabelText = MakeBrush(255, 0x8C, 0x87, 0x7F);
				CustomValueText = MakeBrush(255, 0x2F, 0x2F, 0x2F);
				CustomSectionText = MakeBrush(255, 0x8C, 0x87, 0x7F);
				CustomConnector = MakeBrush(153, 0x8C, 0x87, 0x7F);
				CustomPillB1 = MakeBrush(255, 0xCD, 0xEB, 0xD9);
				CustomPillB2 = MakeBrush(255, 0xCF, 0xE1, 0xF5);
				CustomPillB3 = MakeBrush(255, 0xE0, 0xD8, 0xF3);
				CustomPillB4 = MakeBrush(255, 0xF8, 0xDF, 0xC9);
				CustomPillNB = MakeBrush(255, 0xF5, 0xC9, 0xC9);
				CustomPillText = MakeBrush(255, 0x2B, 0x2B, 0x2B);
			}
			else if (State == State.DataLoaded)
			{
				atr = ATR(AtrPeriod);
				switch (MaType)
				{
					case BarInspectorMaType.SMA: ma = SMA(EmaPeriod); break;
					case BarInspectorMaType.WMA: ma = WMA(EmaPeriod); break;
					default: ma = EMA(EmaPeriod); break;
				}
			}
			else if (State == State.Historical)
			{
				if (ChartControl != null)
					ChartControl.Dispatcher.InvokeAsync(AttachEvents);
				else
					Print("icPA - Bar Inspector: this indicator only works on a chart. Nothing will be shown here.");
			}
			else if (State == State.Terminated)
			{
				isTerminated = true;

				NinjaTrader.Gui.Chart.ChartControl cc = attachedControl ?? ChartControl;
				if (cc != null)
				{
					// Detach and dispose on the UI thread, so nothing is disposed mid-render
					// and the detach also runs if the attach was still queued.
					cc.Dispatcher.InvokeAsync(() =>
					{
						DetachEvents();
						DisposeBrushes();
						DisposeFormats();
					});
				}
				else
				{
					DisposeBrushes();
					DisposeFormats();
				}
			}
		}

		protected override void OnBarUpdate()
		{
			// Keep the child indicators calculated for every bar; the box reads them by index.
			if (atr != null) { double a = atr[0]; }
			if (ma != null) ma.Update();
		}

		#region Mouse handling

		private void AttachEvents()
		{
			if (isTerminated || eventsAttached || ChartControl == null || ChartPanel == null)
				return;

			attachedControl = ChartControl;
			attachedPanel = ChartPanel;

			hoverTimer = new DispatcherTimer(DispatcherPriority.Normal, attachedControl.Dispatcher);
			hoverTimer.Interval = TimeSpan.FromSeconds(HoverDelaySeconds);
			hoverTimer.Tick += OnHoverTimerTick;

			attachedPanel.MouseMove += OnPanelMouseMove;
			attachedPanel.MouseLeave += OnPanelMouseLeave;
			attachedControl.PreviewMouseDown += OnPreviewMouseDown;
			attachedControl.PreviewMouseUp += OnPreviewMouseUp;
			eventsAttached = true;
		}

		private void DetachEvents()
		{
			if (!eventsAttached)
				return;

			if (hoverTimer != null)
			{
				hoverTimer.Stop();
				hoverTimer.Tick -= OnHoverTimerTick;
				hoverTimer = null;
			}
			if (attachedPanel != null)
			{
				attachedPanel.MouseMove -= OnPanelMouseMove;
				attachedPanel.MouseLeave -= OnPanelMouseLeave;
			}
			if (attachedControl != null)
			{
				attachedControl.PreviewMouseDown -= OnPreviewMouseDown;
				attachedControl.PreviewMouseUp -= OnPreviewMouseUp;
			}
			eventsAttached = false;
			attachedPanel = null;
			attachedControl = null;
		}

		// Stores the mouse position in device pixels, panel-relative.
		private void UpdateMousePx(MouseEventArgs e)
		{
			System.Windows.Point p = e.GetPosition(attachedPanel as IInputElement);
			int x = ChartingExtensions.ConvertToHorizontalPixels(p.X, attachedControl.PresentationSource);
			int y = ChartingExtensions.ConvertToVerticalPixels(p.Y, attachedControl.PresentationSource);
			mousePx = new System.Windows.Point(x, y);
		}

		// Finds the bar under the mouse. The mouse must be on the bar itself: within its slot
		// left-to-right and between its high and low (plus a few pixels for tiny bars and dojis).
		private bool TryGetBar(MouseEventArgs e, out int idx)
		{
			idx = -1;
			if (attachedControl == null || attachedPanel == null || ChartBars == null || Bars == null)
				return false;

			UpdateMousePx(e);
			int x = (int)mousePx.X, y = (int)mousePx.Y;

			int i = ChartBars.GetBarIdxByX(attachedControl, x);
			if (i < 0 || i >= Bars.Count || i < ChartBars.FromIndex || i > ChartBars.ToIndex)
				return false;

			// Left-to-right: within half the bar spacing of the bar's centre
			float barX = attachedControl.GetXByBarIndex(ChartBars, i);
			int nb = i > 0 ? i - 1 : i + 1;
			float spacing = nb >= 0 && nb < Bars.Count
				? Math.Abs(attachedControl.GetXByBarIndex(ChartBars, nb) - barX)
				: 10f;
			if (Math.Abs(x - barX) > Math.Max(spacing / 2f, 2f) + 1f)
				return false;

			// Up-and-down: between the bar's high and low
			if (lastScale == null)
				return false;
			float yHigh = lastScale.GetYByValue(Bars.GetHigh(i));
			float yLow = lastScale.GetYByValue(Bars.GetLow(i));
			if (y < yHigh - HitTolerancePx || y > yLow + HitTolerancePx)
				return false;

			idx = i;
			return true;
		}

		private PinnedBox PinAtMouse()
		{
			float mx = (float)mousePx.X, my = (float)mousePx.Y;
			for (int i = pins.Count - 1; i >= 0; i--)
				if (pins[i].HasRect && pins[i].LastRect.Contains(mx, my))
					return pins[i];
			return null;
		}

		private void OnPanelMouseMove(object sender, MouseEventArgs e)
		{
			// Dragging a pinned box takes priority over everything else
			if (dragPin != null)
			{
				if (attachedControl == null || attachedPanel == null)
					return;
				if (e.LeftButton != MouseButtonState.Pressed)
				{
					dragPin = null;
					return;
				}
				UpdateMousePx(e);
				dragPin.OffsetX = dragStartOffsetX + (float)(mousePx.X - dragStartPx.X);
				dragPin.OffsetY = dragStartOffsetY + (float)(mousePx.Y - dragStartPx.Y);
				ForceRefresh();
				return;
			}

			int idx;
			bool onBar = TryGetBar(e, out idx);
			int newIdx = onBar ? idx : -1;

			if (Trigger == BarInspectorTrigger.MiddleClick)
			{
				if (middleHeld && !pinnedThisPress && newIdx != middleIdx)
				{
					middleIdx = newIdx;
					anchorPx = mousePx;
					ForceRefresh();
				}
				return;
			}

			// Hover mode: dragging or panning hides the box.
			if (e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed
				|| e.MiddleButton == MouseButtonState.Pressed)
			{
				ResetHover();
				return;
			}

			if (newIdx != hoverIdx)
			{
				bool wasVisible = hoverVisible;
				hoverIdx = newIdx;
				hoverVisible = false;
				if (hoverTimer != null)
				{
					hoverTimer.Stop();
					if (hoverIdx >= 0)
						hoverTimer.Start();
				}
				if (wasVisible)
					ForceRefresh();
			}
		}

		private void OnHoverTimerTick(object sender, EventArgs e)
		{
			if (hoverTimer != null)
				hoverTimer.Stop();
			if (hoverIdx >= 0)
			{
				hoverVisible = true;
				anchorPx = mousePx;
				ForceRefresh();
			}
		}

		private void OnPanelMouseLeave(object sender, MouseEventArgs e)
		{
			dragPin = null;
			ResetHover();
			if (middleHeld)
			{
				middleHeld = false;
				middleIdx = -1;
				ForceRefresh();
			}
		}

		private void ResetHover()
		{
			if (hoverTimer != null)
				hoverTimer.Stop();
			hoverIdx = -1;
			if (hoverVisible)
			{
				hoverVisible = false;
				ForceRefresh();
			}
		}

		private static bool CtrlDown()
		{
			return (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
		}

		private static bool ShiftDown()
		{
			return (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
		}

		// Pins the bar's box, or unpins it if already pinned.
		private void TogglePin(int idx)
		{
			for (int i = 0; i < pins.Count; i++)
			{
				if (pins[i].BarIndex == idx)
				{
					pins.RemoveAt(i);
					return;
				}
			}
			pins.Add(new PinnedBox { BarIndex = idx });
		}

		private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
		{
			if (attachedPanel == null || !attachedPanel.IsMouseOver)
				return;

			int idx;
			bool onBar = TryGetBar(e, out idx);
			if (attachedControl != null)
				UpdateMousePx(e);

			// Left button: the X, dragging and double-click reset on pinned boxes only.
			// A press anywhere else is left to NinjaTrader (chart move, drawing tools).
			if (e.ChangedButton == MouseButton.Left)
			{
				for (int i = pins.Count - 1; i >= 0; i--)
				{
					if (pins[i].HasClose && pins[i].CloseRect.Contains((float)mousePx.X, (float)mousePx.Y))
					{
						pins.RemoveAt(i);
						e.Handled = true;
						ForceRefresh();
						return;
					}
				}

				PinnedBox hit = PinAtMouse();
				if (hit != null)
				{
					e.Handled = true;
					if (e.ClickCount >= 2)
					{
						hit.OffsetX = 0f;
						hit.OffsetY = 0f;
						dragPin = null;
						ForceRefresh();
						return;
					}
					dragPin = hit;
					dragStartPx = mousePx;
					// Start from where the box is drawn now, so it doesn't jump
					dragStartOffsetX = hit.LastRect.X - hit.DefaultX;
					dragStartOffsetY = hit.LastRect.Y - hit.DefaultY;
				}
				return;
			}

			if (e.ChangedButton != MouseButton.Middle)
				return;

			pinnedThisPress = false;

			// Ctrl + Shift + middle-click anywhere: clear all pins
			if (EnablePinning && CtrlDown() && ShiftDown())
			{
				pins.Clear();
				pinnedThisPress = true;
				ResetHover();
				e.Handled = true;
				if (Trigger == BarInspectorTrigger.MiddleClick)
				{
					middleHeld = true;
					middleIdx = -1;
				}
				ForceRefresh();
				return;
			}

			// Ctrl + middle-click on a bar: pin or unpin (both trigger modes)
			if (EnablePinning && onBar && CtrlDown())
			{
				TogglePin(idx);
				pinnedThisPress = true;
				ResetHover();
				e.Handled = true;
				if (Trigger == BarInspectorTrigger.MiddleClick)
				{
					middleHeld = true;   // track the release, but don't show a live box
					middleIdx = -1;
				}
				ForceRefresh();
				return;
			}

			if (Trigger == BarInspectorTrigger.MiddleClick)
			{
				// Swallow the click so NinjaTrader's own mini Data Box does not open.
				e.Handled = true;
				middleHeld = true;
				middleIdx = onBar ? idx : -1;
				anchorPx = mousePx;
				ForceRefresh();
			}
		}

		private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
		{
			if (e.ChangedButton == MouseButton.Left)
			{
				if (dragPin != null)
				{
					dragPin = null;
					e.Handled = true;
				}
				return;
			}

			if (e.ChangedButton != MouseButton.Middle || !middleHeld)
				return;

			e.Handled = true;

			// Ctrl pressed while holding middle: pin (or unpin) on release
			if (EnablePinning && !pinnedThisPress && middleIdx >= 0 && CtrlDown())
				TogglePin(middleIdx);

			middleHeld = false;
			middleIdx = -1;
			pinnedThisPress = false;
			ForceRefresh();
		}

		#endregion

		#region Content

		private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
		private static readonly string[] BracketNames = { "B1", "B2", "B3", "B4" };

		private BoxContent BuildContent(int i)
		{
			var c = new BoxContent();
			MasterInstrument mi = Instrument.MasterInstrument;
			double tick = TickSize;
			double tickValue = mi.PointValue * tick;

			double o = Bars.GetOpen(i), h = Bars.GetHigh(i), l = Bars.GetLow(i), cl = Bars.GetClose(i);
			long vol = Bars.GetVolume(i);
			DateTime t = Bars.GetTime(i);

			c.Header = FormatTime(t) + "  ·  " + BarsPeriod.ToString();

			int barTicks = (int)Math.Round((h - l) / tick);

			double atrPts = double.NaN, atrTicks = double.NaN;
			if (atr != null && atr.Value.IsValidDataPointAt(i))
			{
				atrPts = atr.Value.GetValueAt(i);
				atrTicks = atrPts / tick;
			}

			// Bar section
			if (ShowBarSection)
			{
				c.Rows.Add(new Row { IsSection = true, Label = "Bar" });
				c.Rows.Add(new Row { Label = "O / H", Value = mi.FormatPrice(o) + " / " + mi.FormatPrice(h) });
				c.Rows.Add(new Row { Label = "L / C", Value = mi.FormatPrice(l) + " / " + mi.FormatPrice(cl) });

				string volText = vol.ToString("N0", Inv);
				int lookback = Math.Min(RelVolumeLookback, i);
				if (lookback > 0)
				{
					double sum = 0;
					for (int k = i - lookback; k < i; k++)
						sum += Bars.GetVolume(k);
					double avg = sum / lookback;
					if (avg > 0)
						volText += " (" + (vol / avg).ToString("0.0", Inv) + "× avg)";
				}
				c.Rows.Add(new Row { Label = "Volume", Value = volText });

				string duration = "n/a";
				if (i > 0 && !Bars.IsFirstBarOfSessionByIndex(i))
					duration = FormatDuration(t - Bars.GetTime(i - 1));
				c.Rows.Add(new Row { Label = "Duration", Value = duration });

				c.Rows.Add(new Row { Label = "Bar size", Value = barTicks.ToString(Inv) + " ticks (" + (h - l).ToString("0.00##", Inv) + " pts)" });

				if (ShowBarAnatomy)
				{
					int bodyTicks = (int)Math.Round(Math.Abs(cl - o) / tick);
					int upTicks = (int)Math.Round((h - Math.Max(o, cl)) / tick);
					int downTicks = (int)Math.Round((Math.Min(o, cl) - l) / tick);
					c.Rows.Add(new Row { Label = "Body", Value = bodyTicks.ToString(Inv) + " ticks" });
					c.Rows.Add(new Row { Label = "Wicks up / down", Value = upTicks.ToString(Inv) + " / " + downTicks.ToString(Inv) + " ticks" });
					string closePos = h > l ? ((cl - l) / (h - l) * 100.0).ToString("0", Inv) + "%" : "n/a";
					c.Rows.Add(new Row { Label = "Close in range", Value = closePos });
				}
			}

			// Risk section
			if (ShowRiskSection)
			{
				c.Rows.Add(new Row { IsSection = true, Label = "Risk" });

				double comm = CommissionPerContract;
				double riskOne = (barTicks + SignalExtraTicks) * tickValue + comm;
				c.Rows.Add(new Row { Label = "Risk if signal (1 ct)", Value = RiskText(riskOne, comm) });

				if (Sizing == BarInspectorSizing.FixedContracts)
				{
					int n = FixedContracts;
					c.Rows.Add(new Row { Label = "Risk at " + n.ToString(Inv) + " ct", Value = RiskText(riskOne * n, comm * n) });
				}
				else if (Sizing == BarInspectorSizing.Brackets)
				{
					if (!double.IsNaN(atrTicks))
					{
						int b = PickBracket(atrTicks);
						if (b >= 0)
						{
							int n = BracketContracts(b);
							c.Rows.Add(new Row
							{
								Label = "Bracket",
								Value = BracketNames[b] + " · PT " + BracketProfit(b).ToString(Inv) + " / SL " + BracketStop(b).ToString(Inv),
								Pill = b
							});
							c.Rows.Add(new Row { Label = "Risk at sizing", Value = BracketNames[b] + " × " + n.ToString(Inv) + " ct = " + RiskText(riskOne * n, comm * n) });
						}
						else
						{
							c.Rows.Add(new Row { Label = "Bracket", Value = "NB", Pill = 4 });
							c.Rows.Add(new Row { Label = "Risk at sizing", Value = "NB" });
						}
					}
					else
					{
						c.Rows.Add(new Row { Label = "Bracket", Value = "n/a" });
						c.Rows.Add(new Row { Label = "Risk at sizing", Value = "n/a" });
					}
				}
			}

			// Context section
			if (ShowContextSection)
			{
				c.Rows.Add(new Row { IsSection = true, Label = "Context" });

				string atrLabel = "ATR(" + AtrPeriod.ToString(Inv) + ")";
				if (!double.IsNaN(atrTicks))
				{
					c.Rows.Add(new Row { Label = atrLabel, Value = atrPts.ToString("0.00", Inv) + " (" + atrTicks.ToString("0.#", Inv) + " ticks)" });
					string vsAtr = atrTicks > 0 ? (barTicks / atrTicks).ToString("0.0", Inv) + "× ATR" : "n/a";
					c.Rows.Add(new Row { Label = "Size vs ATR", Value = vsAtr });
				}
				else
				{
					c.Rows.Add(new Row { Label = atrLabel, Value = "n/a" });
					c.Rows.Add(new Row { Label = "Size vs ATR", Value = "n/a" });
				}

				// Distance to the moving average from the nearest extreme
				string maName = MaType.ToString();
				string maText = "n/a";
				if (ma != null && ma.Value.IsValidDataPointAt(i))
				{
					double m = ma.Value.GetValueAt(i);
					if (l > m)
						maText = "+" + ((int)Math.Round((l - m) / tick)).ToString(Inv) + " ticks above";
					else if (h < m)
						maText = ((int)Math.Round((m - h) / tick)).ToString(Inv) + " ticks below";
					else
						maText = "Touching " + maName;
				}
				c.Rows.Add(new Row { Label = maName + "(" + EmaPeriod.ToString(Inv) + ") distance", Value = maText });
			}

			return c;
		}

		private string FormatTime(DateTime t)
		{
			string date;
			switch (DateFormat)
			{
				case BarInspectorDateFormat.DayMonthYear: date = t.ToString("d/M/yyyy", Inv); break;
				case BarInspectorDateFormat.YearMonthDay: date = t.ToString("yyyy-MM-dd", Inv); break;
				default: date = t.ToString("M/d/yyyy", Inv); break;
			}
			string time = TimeFormat == BarInspectorTimeFormat.Hours12
				? t.ToString("h:mm:ss.fff tt", Inv)
				: t.ToString("HH:mm:ss.fff", Inv);
			return date + "  " + time;
		}

		private static string RiskText(double total, double comm)
		{
			return comm > 0 ? Money(total) + " (incl. " + Money(comm) + " comm)" : Money(total);
		}

		// Smallest bracket (with contracts > 0) whose stop covers the ATR in ticks; -1 = NB.
		private int PickBracket(double atrTicks)
		{
			for (int b = 0; b < 4; b++)
			{
				if (BracketContracts(b) <= 0)
					continue;
				if (BracketStop(b) >= atrTicks - 1e-9)
					return b;
			}
			return -1;
		}

		private int BracketProfit(int b)
		{
			switch (b)
			{
				case 0: return B1ProfitTicks;
				case 1: return B2ProfitTicks;
				case 2: return B3ProfitTicks;
				default: return B4ProfitTicks;
			}
		}

		private int BracketStop(int b)
		{
			switch (b)
			{
				case 0: return B1StopTicks;
				case 1: return B2StopTicks;
				case 2: return B3StopTicks;
				default: return B4StopTicks;
			}
		}

		private int BracketContracts(int b)
		{
			switch (b)
			{
				case 0: return B1Contracts;
				case 1: return B2Contracts;
				case 2: return B3Contracts;
				default: return B4Contracts;
			}
		}

		private static string Money(double v)
		{
			return "$" + v.ToString("#,##0.00", Inv);
		}

		private static string FormatDuration(TimeSpan d)
		{
			if (d.TotalSeconds < 60)
				return ((int)d.TotalSeconds).ToString(Inv) + "s";
			if (d.TotalMinutes < 60)
				return ((int)d.TotalMinutes).ToString(Inv) + "m " + d.Seconds.ToString("00", Inv) + "s";
			return ((int)d.TotalHours).ToString(Inv) + "h " + d.Minutes.ToString("00", Inv) + "m";
		}

		#endregion

		#region Rendering

		public override void OnRenderTargetChanged()
		{
			DisposeBrushes();
			DisposeFormats();

			if (RenderTarget == null || isTerminated)
				return;

			CreateResources();
		}

		protected override void OnRender(ChartControl chartControl, ChartScale chartScale)
		{
			base.OnRender(chartControl, chartScale);
			lastScale = chartScale;

			if (RenderTarget == null || Bars == null || ChartBars == null || Bars.Count == 0)
				return;

			int liveIdx = -1;
			if (Trigger == BarInspectorTrigger.Hover && hoverVisible)
				liveIdx = hoverIdx;
			else if (Trigger == BarInspectorTrigger.MiddleClick && middleHeld)
				liveIdx = middleIdx;

			if (liveIdx < 0 && pins.Count == 0)
				return;

			// Resources come from OnRenderTargetChanged; skip the frame if they are not ready.
			if (fmtBody == null || lightBrushes == null || darkBrushes == null || customBrushes == null)
				return;

			ThemeBrushes tb = SelectBrushes();
			int lastIdx = Bars.Count - 1;

			D2D.AntialiasMode oldAa = RenderTarget.AntialiasMode;
			RenderTarget.AntialiasMode = D2D.AntialiasMode.PerPrimitive;
			try
			{
				float left = ChartPanel.X, top = ChartPanel.Y;
				float right = ChartPanel.X + ChartPanel.W, bottom = ChartPanel.Y + ChartPanel.H;
				placedRects.Clear();

				// Pinned boxes, attached to their bars
				for (int p = 0; p < pins.Count; p++)
				{
					PinnedBox pin = pins[p];
					pin.HasClose = false;
					pin.HasRect = false;
					int i = pin.BarIndex;
					if (i < 0 || i >= Bars.Count || i < ChartBars.FromIndex || i > ChartBars.ToIndex)
						continue;

					// Rebuild only while the bar is still forming
					if (pin.Content == null || !pin.IsFinal)
					{
						pin.Content = BuildContent(i);
						pin.Size = MeasureBox(pin.Content, true);
						pin.IsFinal = i < lastIdx;
					}
					SharpDX.Size2F size = pin.Size;

					float barX = chartControl.GetXByBarIndex(ChartBars, i);
					float yHigh = chartScale.GetYByValue(Bars.GetHigh(i));
					float yLow = chartScale.GetYByValue(Bars.GetLow(i));

					// Default position: above the bar if it fits, else below, centred and kept on screen
					bool above = yHigh - 30f - size.Height >= top + 4f;
					pin.DefaultX = Clamp(barX - size.Width / 2f, left + 4f, right - size.Width - 4f);
					pin.DefaultY = above ? yHigh - 30f - size.Height : yLow + 30f;

					bool moved = pin.OffsetX != 0f || pin.OffsetY != 0f;
					float bx, by;
					SharpDX.RectangleF rect;
					if (moved)
					{
						bx = Clamp(pin.DefaultX + pin.OffsetX, left + 4f, right - size.Width - 4f);
						by = Clamp(pin.DefaultY + pin.OffsetY, top + 4f, bottom - size.Height - 4f);
						rect = new SharpDX.RectangleF(bx, by, size.Width, size.Height);
					}
					else
					{
						bx = pin.DefaultX;
						by = pin.DefaultY;
						rect = new SharpDX.RectangleF(bx, by, size.Width, size.Height);
						for (int n = 0; n < 12 && OverlapsPlaced(rect); n++)
						{
							by += above ? -(size.Height + 8f) : (size.Height + 8f);
							rect = new SharpDX.RectangleF(bx, by, size.Width, size.Height);
						}
					}
					placedRects.Add(rect);
					pin.LastRect = rect;
					pin.HasRect = true;

					DrawConnector(barX, yHigh, yLow, rect, tb);
					DrawBox(pin.Content, bx, by, size.Width, size.Height, pin, tb);
				}

				// Live box (hover or middle-click), drawn on top
				if (liveIdx >= 0 && liveIdx < Bars.Count)
				{
					if (liveContent == null || liveContentIdx != liveIdx || !liveIsFinal)
					{
						liveContent = BuildContent(liveIdx);
						liveSize = MeasureBox(liveContent, false);
						liveContentIdx = liveIdx;
						liveIsFinal = liveIdx < lastIdx;
					}
					SharpDX.Size2F size = liveSize;
					float ax = (float)anchorPx.X, ay = (float)anchorPx.Y;

					float bx = ax + 16f;
					if (bx + size.Width > right - 4f)
						bx = ax - 16f - size.Width;
					float by = ay + 16f;
					if (by + size.Height > bottom - 4f)
						by = ay - 16f - size.Height;

					bx = Clamp(bx, left + 4f, right - size.Width - 4f);
					by = Clamp(by, top + 4f, bottom - size.Height - 4f);
					DrawBox(liveContent, bx, by, size.Width, size.Height, null, tb);
				}
			}
			finally
			{
				RenderTarget.AntialiasMode = oldAa;
			}
		}

		// Thin line from the bar to the nearest point of its box, wherever the box sits.
		private void DrawConnector(float barX, float yHigh, float yLow, SharpDX.RectangleF rect, ThemeBrushes tb)
		{
			float centreY = rect.Y + rect.Height / 2f;
			float barY;
			if (centreY < yHigh) barY = yHigh - 3f;
			else if (centreY > yLow) barY = yLow + 3f;
			else barY = centreY;

			float cx = Clamp(barX, rect.Left, rect.Right);
			float cy = Clamp(barY, rect.Top, rect.Bottom);
			if (Math.Abs(cx - barX) < 0.5f && Math.Abs(cy - barY) < 0.5f)
				return; // box sits over the bar

			RenderTarget.DrawLine(new SharpDX.Vector2(barX, barY), new SharpDX.Vector2(cx, cy), tb.Line, 1f);
		}

		private bool OverlapsPlaced(SharpDX.RectangleF rect)
		{
			for (int k = 0; k < placedRects.Count; k++)
				if (placedRects[k].Intersects(rect))
					return true;
			return false;
		}

		private static float Clamp(float v, float min, float max)
		{
			if (max < min) return min;
			return v < min ? min : (v > max ? max : v);
		}

		// Text layouts depend on the text, so they are created per call inside a using block.
		private float TextWidth(string s, DW.TextFormat f)
		{
			using (var tl = new DW.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, s, f, 4000f, 400f))
				return tl.Metrics.Width;
		}

		private SharpDX.Size2F MeasureBox(BoxContent c, bool pinned)
		{
			float labelW = 0f, valueW = 0f, height = Pad * 2f + HeaderH;
			for (int k = 0; k < c.Rows.Count; k++)
			{
				Row r = c.Rows[k];
				if (r.IsSection)
				{
					height += SectionH;
					continue;
				}
				labelW = Math.Max(labelW, TextWidth(r.Label, fmtBody));
				float vw = TextWidth(r.Value ?? "", fmtBody) + (r.Pill >= 0 ? PillPad * 2f : 0f);
				valueW = Math.Max(valueW, vw);
				height += RowH;
			}
			float headerW = TextWidth(c.Header, fmtHeader) + (pinned ? 24f : 0f);
			float width = Math.Max(Pad * 2f + labelW + ColGap + valueW, Pad * 2f + headerW);
			return new SharpDX.Size2F((float)Math.Ceiling(width), (float)Math.Ceiling(height));
		}

		private void DrawText(string s, DW.TextFormat f, D2D.Brush brush, float x, float y, float lineH)
		{
			using (var tl = new DW.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, s, f, 4000f, 400f))
			{
				float ty = y + (lineH - tl.Metrics.Height) / 2f;
				RenderTarget.DrawTextLayout(new SharpDX.Vector2(x, ty), tl, brush, D2D.DrawTextOptions.NoSnap);
			}
		}

		private void DrawBox(BoxContent c, float x, float y, float w, float h, PinnedBox pin, ThemeBrushes tb)
		{
			var rr = new D2D.RoundedRectangle { Rect = new SharpDX.RectangleF(x, y, w, h), RadiusX = 6f, RadiusY = 6f };
			RenderTarget.FillRoundedRectangle(rr, tb.Bg);
			if (pin != null)
				RenderTarget.DrawRoundedRectangle(rr, tb.Border, 1f);

			float cy = y + Pad;
			DrawText(c.Header, fmtHeader, tb.Value, x + Pad, cy, HeaderH);

			if (pin != null)
			{
				const float s = 9f;
				float cx = x + w - Pad - s;
				float ccy = cy + (HeaderH - s) / 2f;
				RenderTarget.DrawLine(new SharpDX.Vector2(cx, ccy), new SharpDX.Vector2(cx + s, ccy + s), tb.Label, 1.5f);
				RenderTarget.DrawLine(new SharpDX.Vector2(cx + s, ccy), new SharpDX.Vector2(cx, ccy + s), tb.Label, 1.5f);
				pin.CloseRect = new SharpDX.RectangleF(cx - 5f, ccy - 5f, s + 10f, s + 10f);
				pin.HasClose = true;
			}
			cy += HeaderH;

			bool firstSection = true;
			for (int k = 0; k < c.Rows.Count; k++)
			{
				Row r = c.Rows[k];
				if (r.IsSection)
				{
					if (!firstSection)
						RenderTarget.DrawLine(new SharpDX.Vector2(x + Pad, cy + 2f), new SharpDX.Vector2(x + w - Pad, cy + 2f), tb.Line, 0.75f);
					DrawText(r.Label, fmtSection, tb.Section, x + Pad, cy + 2f, SectionH);
					cy += SectionH;
					firstSection = false;
					continue;
				}

				DrawText(r.Label, fmtBody, tb.Label, x + Pad, cy, RowH);

				string v = r.Value ?? "";
				float vw = TextWidth(v, fmtBody);
				if (r.Pill >= 0 && r.Pill < tb.Pills.Length && tb.Pills[r.Pill] != null)
				{
					float px = x + w - Pad - vw - PillPad * 2f;
					var pill = new D2D.RoundedRectangle
					{
						Rect = new SharpDX.RectangleF(px, cy + 2f, vw + PillPad * 2f, RowH - 4f),
						RadiusX = 5f, RadiusY = 5f
					};
					RenderTarget.FillRoundedRectangle(pill, tb.Pills[r.Pill]);
					DrawText(v, fmtBody, tb.PillText, px + PillPad, cy, RowH);
				}
				else
				{
					DrawText(v, fmtBody, tb.Value, x + w - Pad - vw, cy, RowH);
				}
				cy += RowH;
			}
		}

		private ThemeBrushes SelectBrushes()
		{
			switch (Theme)
			{
				case BarInspectorTheme.Custom: return customBrushes;
				case BarInspectorTheme.Dark: return darkBrushes;
				case BarInspectorTheme.Light: return lightBrushes;
				default: return IsDarkBackground() ? darkBrushes : lightBrushes;
			}
		}

		private bool IsDarkBackground()
		{
			var scb = ChartControl != null && ChartControl.Properties != null
				? ChartControl.Properties.ChartBackground as WMedia.SolidColorBrush
				: null;
			if (scb == null)
				return true;
			WMedia.Color col = scb.Color;
			double lum = (0.299 * col.R + 0.587 * col.G + 0.114 * col.B) / 255.0;
			return lum < 0.5;
		}

		private static SharpDX.Color4 Hex(string hex, float alpha = 1f)
		{
			int v = Convert.ToInt32(hex.TrimStart('#'), 16);
			return new SharpDX.Color4(((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f, alpha);
		}

		// WPF brush colour to SharpDX, falling back when the brush is not a plain colour.
		private static SharpDX.Color4 ToColor4(WMedia.Brush b, SharpDX.Color4 fallback, float alphaFactor = 1f)
		{
			var scb = b as WMedia.SolidColorBrush;
			if (scb == null)
				return new SharpDX.Color4(fallback.Red, fallback.Green, fallback.Blue, fallback.Alpha * alphaFactor);
			WMedia.Color c = scb.Color;
			return new SharpDX.Color4(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f * alphaFactor);
		}

		private static WMedia.SolidColorBrush MakeBrush(byte a, byte r, byte g, byte b)
		{
			var brush = new WMedia.SolidColorBrush(WMedia.Color.FromArgb(a, r, g, b));
			brush.Freeze();
			return brush;
		}

		private ThemeBrushes BuildTheme(SharpDX.Color4 bg, SharpDX.Color4 border, SharpDX.Color4 label, SharpDX.Color4 value,
			SharpDX.Color4 section, SharpDX.Color4 line, SharpDX.Color4[] pills, SharpDX.Color4 pillText)
		{
			var tb = new ThemeBrushes
			{
				Bg = new D2D.SolidColorBrush(RenderTarget, bg),
				Border = new D2D.SolidColorBrush(RenderTarget, border),
				Label = new D2D.SolidColorBrush(RenderTarget, label),
				Value = new D2D.SolidColorBrush(RenderTarget, value),
				Section = new D2D.SolidColorBrush(RenderTarget, section),
				Line = new D2D.SolidColorBrush(RenderTarget, line),
				PillText = new D2D.SolidColorBrush(RenderTarget, pillText)
			};
			for (int i = 0; i < tb.Pills.Length; i++)
				tb.Pills[i] = new D2D.SolidColorBrush(RenderTarget, pills[i]);
			return tb;
		}

		// Creates every SharpDX resource. Called from OnRenderTargetChanged only.
		// All three theme sets are built so Auto can follow the chart background without re-creating anything.
		private void CreateResources()
		{
			var factory = NinjaTrader.Core.Globals.DirectWriteFactory;
			string family = string.IsNullOrWhiteSpace(FontFamilyName) ? "Segoe UI" : FontFamilyName.Trim();
			fmtBody = new DW.TextFormat(factory, family, DW.FontWeight.Normal, DW.FontStyle.Normal, FontSize)
				{ WordWrapping = DW.WordWrapping.NoWrap };
			fmtHeader = new DW.TextFormat(factory, family, DW.FontWeight.SemiBold, DW.FontStyle.Normal, FontSize + 1)
				{ WordWrapping = DW.WordWrapping.NoWrap };
			fmtSection = new DW.TextFormat(factory, family, DW.FontWeight.Normal, DW.FontStyle.Normal, Math.Max(8, FontSize - 1))
				{ WordWrapping = DW.WordWrapping.NoWrap };

			float a = BoxOpacity / 100f;

			// Pastel bracket pills (B1 mint, B2 sky, B3 lavender, B4 peach, NB rose)
			SharpDX.Color4[] pastel = { Hex("#CDEBD9"), Hex("#CFE1F5"), Hex("#E0D8F3"), Hex("#F8DFC9"), Hex("#F5C9C9") };
			SharpDX.Color4 pastelText = Hex("#2B2B2B");

			darkBrushes = BuildTheme(Hex("#2A2C30", a), Hex("#4C4F57"), Hex("#A09C94"), Hex("#E8E6E1"),
				Hex("#A09C94"), Hex("#A09C94", 0.6f), pastel, pastelText);

			lightBrushes = BuildTheme(Hex("#FAF8F5", a), Hex("#D9D4CC"), Hex("#8C877F"), Hex("#2F2F2F"),
				Hex("#8C877F"), Hex("#8C877F", 0.6f), pastel, pastelText);

			SharpDX.Color4[] customPills =
			{
				ToColor4(CustomPillB1, pastel[0]),
				ToColor4(CustomPillB2, pastel[1]),
				ToColor4(CustomPillB3, pastel[2]),
				ToColor4(CustomPillB4, pastel[3]),
				ToColor4(CustomPillNB, pastel[4])
			};
			customBrushes = BuildTheme(
				ToColor4(CustomBackground, Hex("#FAF8F5"), a),
				ToColor4(CustomBorder, Hex("#D9D4CC")),
				ToColor4(CustomLabelText, Hex("#8C877F")),
				ToColor4(CustomValueText, Hex("#2F2F2F")),
				ToColor4(CustomSectionText, Hex("#8C877F")),
				ToColor4(CustomConnector, Hex("#8C877F", 0.6f)),
				customPills,
				ToColor4(CustomPillText, pastelText));
		}

		private void DisposeBrushes()
		{
			if (lightBrushes != null) { lightBrushes.Dispose(); lightBrushes = null; }
			if (darkBrushes != null) { darkBrushes.Dispose(); darkBrushes = null; }
			if (customBrushes != null) { customBrushes.Dispose(); customBrushes = null; }
		}

		private static void DisposeOne(ref D2D.SolidColorBrush b)
		{
			if (b != null)
			{
				b.Dispose();
				b = null;
			}
		}

		private void DisposeFormats()
		{
			if (fmtBody != null) { fmtBody.Dispose(); fmtBody = null; }
			if (fmtHeader != null) { fmtHeader.Dispose(); fmtHeader = null; }
			if (fmtSection != null) { fmtSection.Dispose(); fmtSection = null; }
		}

		#endregion

		#region Properties

		// ---- 1. General ----

		[Display(Name = "Trigger mode", Description = "MiddleClick: hold the middle mouse button on a bar (replaces NinjaTrader's mini Data Box). Hover: rest the mouse on a bar.", GroupName = "1. General", Order = 1)]
		public BarInspectorTrigger Trigger { get; set; }

		[Range(0.5, 10.0)]
		[Display(Name = "Hover delay (seconds)", Description = "Hover mode only: how long the mouse must rest on a bar before its box appears.", GroupName = "1. General", Order = 2)]
		public double HoverDelaySeconds { get; set; }

		[Display(Name = "Enable pinning", Description = "Ctrl + middle-click on a bar pins its box; again to unpin. Ctrl + Shift + middle-click clears all. Left-drag moves a pinned box; double-click resets it.", GroupName = "1. General", Order = 3)]
		public bool EnablePinning { get; set; }

		[Display(Name = "Show Bar section", Description = "OHLC, volume, duration and bar size.", GroupName = "1. General", Order = 4)]
		public bool ShowBarSection { get; set; }

		[Display(Name = "Show bar anatomy", Description = "Body, wicks and where the bar closed in its range (part of the Bar section).", GroupName = "1. General", Order = 5)]
		public bool ShowBarAnatomy { get; set; }

		[Display(Name = "Show Risk section", Description = "Risk if signal and risk at your sizing.", GroupName = "1. General", Order = 6)]
		public bool ShowRiskSection { get; set; }

		[Display(Name = "Show Context section", Description = "ATR, bar size vs ATR and distance to the moving average.", GroupName = "1. General", Order = 7)]
		public bool ShowContextSection { get; set; }

		[Display(Name = "Sizing mode", Description = "Off: risk for 1 contract only. FixedContracts: also risk at the contracts below. Brackets: bracket picked by ATR, with risk at its contracts.", GroupName = "1. General", Order = 8)]
		public BarInspectorSizing Sizing { get; set; }

		[Range(1, 1000)]
		[Display(Name = "Fixed contracts", Description = "Contracts used for the risk row in FixedContracts sizing mode.", GroupName = "1. General", Order = 9)]
		public int FixedContracts { get; set; }

		[Range(0.0, 1000.0)]
		[Display(Name = "Round-trip commission per contract ($)", Description = "Your own commission, added to the risk rows. 0 turns it off.", GroupName = "1. General", Order = 10)]
		public double CommissionPerContract { get; set; }

		[Range(1, 500)]
		[Display(Name = "ATR period", Description = "Period of the ATR used for the Context section and bracket sizing.", GroupName = "1. General", Order = 11)]
		public int AtrPeriod { get; set; }

		[Display(Name = "MA type", Description = "Moving average used for the distance row.", GroupName = "1. General", Order = 12)]
		public BarInspectorMaType MaType { get; set; }

		[Range(1, 500)]
		[Display(Name = "MA period", Description = "Period of the moving average used for the distance row.", GroupName = "1. General", Order = 13)]
		public int EmaPeriod { get; set; }

		[Range(0, 500)]
		[Display(Name = "Relative volume lookback (bars)", Description = "Volume is compared with the average of this many previous bars. 0 turns it off.", GroupName = "1. General", Order = 14)]
		public int RelVolumeLookback { get; set; }

		[Range(0, 20)]
		[Display(Name = "Signal risk extra ticks (entry + stop)", Description = "Ticks added to the bar size for the risk: 1 for the entry beyond the bar plus 1 for the stop beyond the other end.", GroupName = "1. General", Order = 15)]
		public int SignalExtraTicks { get; set; }

		// ---- 2. Visuals ----

		[Display(Name = "Theme", Description = "Box colours. Auto picks Light or Dark from the chart background. Custom uses the colours below.", GroupName = "2. Visuals", Order = 1)]
		public BarInspectorTheme Theme { get; set; }

		[Display(Name = "Font family", Description = "Font used in the box, e.g. Segoe UI or Consolas.", GroupName = "2. Visuals", Order = 2)]
		public string FontFamilyName { get; set; }

		[Range(8, 24)]
		[Display(Name = "Font size", Description = "Text size of the box.", GroupName = "2. Visuals", Order = 3)]
		public int FontSize { get; set; }

		[Range(30, 100)]
		[Display(Name = "Box opacity (%)", Description = "Opacity of the box background.", GroupName = "2. Visuals", Order = 4)]
		public int BoxOpacity { get; set; }

		[Display(Name = "Time format", Description = "24-hour or 12-hour time in the header.", GroupName = "2. Visuals", Order = 5)]
		public BarInspectorTimeFormat TimeFormat { get; set; }

		[Display(Name = "Date format", Description = "Date format in the header.", GroupName = "2. Visuals", Order = 6)]
		public BarInspectorDateFormat DateFormat { get; set; }

		[XmlIgnore]
		[Display(Name = "Custom: background", Description = "Custom theme only.", GroupName = "2. Visuals", Order = 20)]
		public WMedia.Brush CustomBackground { get; set; }
		[Browsable(false)]
		public string CustomBackgroundSerializable { get { return Serialize.BrushToString(CustomBackground); } set { CustomBackground = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: border", Description = "Custom theme only. Border of pinned boxes.", GroupName = "2. Visuals", Order = 21)]
		public WMedia.Brush CustomBorder { get; set; }
		[Browsable(false)]
		public string CustomBorderSerializable { get { return Serialize.BrushToString(CustomBorder); } set { CustomBorder = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: label text", Description = "Custom theme only. Row labels and the X.", GroupName = "2. Visuals", Order = 22)]
		public WMedia.Brush CustomLabelText { get; set; }
		[Browsable(false)]
		public string CustomLabelTextSerializable { get { return Serialize.BrushToString(CustomLabelText); } set { CustomLabelText = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: value text", Description = "Custom theme only. Values and the header.", GroupName = "2. Visuals", Order = 23)]
		public WMedia.Brush CustomValueText { get; set; }
		[Browsable(false)]
		public string CustomValueTextSerializable { get { return Serialize.BrushToString(CustomValueText); } set { CustomValueText = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: section heading", Description = "Custom theme only. Bar, Risk and Context headings.", GroupName = "2. Visuals", Order = 24)]
		public WMedia.Brush CustomSectionText { get; set; }
		[Browsable(false)]
		public string CustomSectionTextSerializable { get { return Serialize.BrushToString(CustomSectionText); } set { CustomSectionText = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: connector line", Description = "Custom theme only. Line from a pinned box to its bar, and section dividers.", GroupName = "2. Visuals", Order = 25)]
		public WMedia.Brush CustomConnector { get; set; }
		[Browsable(false)]
		public string CustomConnectorSerializable { get { return Serialize.BrushToString(CustomConnector); } set { CustomConnector = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: B1 pill", Description = "Custom theme only.", GroupName = "2. Visuals", Order = 26)]
		public WMedia.Brush CustomPillB1 { get; set; }
		[Browsable(false)]
		public string CustomPillB1Serializable { get { return Serialize.BrushToString(CustomPillB1); } set { CustomPillB1 = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: B2 pill", Description = "Custom theme only.", GroupName = "2. Visuals", Order = 27)]
		public WMedia.Brush CustomPillB2 { get; set; }
		[Browsable(false)]
		public string CustomPillB2Serializable { get { return Serialize.BrushToString(CustomPillB2); } set { CustomPillB2 = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: B3 pill", Description = "Custom theme only.", GroupName = "2. Visuals", Order = 28)]
		public WMedia.Brush CustomPillB3 { get; set; }
		[Browsable(false)]
		public string CustomPillB3Serializable { get { return Serialize.BrushToString(CustomPillB3); } set { CustomPillB3 = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: B4 pill", Description = "Custom theme only.", GroupName = "2. Visuals", Order = 29)]
		public WMedia.Brush CustomPillB4 { get; set; }
		[Browsable(false)]
		public string CustomPillB4Serializable { get { return Serialize.BrushToString(CustomPillB4); } set { CustomPillB4 = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: NB pill", Description = "Custom theme only.", GroupName = "2. Visuals", Order = 30)]
		public WMedia.Brush CustomPillNB { get; set; }
		[Browsable(false)]
		public string CustomPillNBSerializable { get { return Serialize.BrushToString(CustomPillNB); } set { CustomPillNB = Serialize.StringToBrush(value); } }

		[XmlIgnore]
		[Display(Name = "Custom: pill text", Description = "Custom theme only.", GroupName = "2. Visuals", Order = 31)]
		public WMedia.Brush CustomPillText { get; set; }
		[Browsable(false)]
		public string CustomPillTextSerializable { get { return Serialize.BrushToString(CustomPillText); } set { CustomPillText = Serialize.StringToBrush(value); } }

		// ---- 3. Offsets & Thresholds ----

		[Range(1, 500)] [Display(Name = "B1 PT ticks", Description = "Profit target of bracket B1, in ticks. Shown in the Bracket row.", GroupName = "3. Offsets & Thresholds", Order = 1)]  public int B1ProfitTicks { get; set; }
		[Range(1, 500)] [Display(Name = "B1 SL ticks", Description = "Stop of bracket B1, in ticks. B1 is suggested when the ATR fits within it.", GroupName = "3. Offsets & Thresholds", Order = 2)]  public int B1StopTicks { get; set; }
		[Range(0, 100)] [Display(Name = "B1 contracts", Description = "Contracts traded with B1. 0 skips this bracket.", GroupName = "3. Offsets & Thresholds", Order = 3)] public int B1Contracts { get; set; }
		[Range(1, 500)] [Display(Name = "B2 PT ticks", Description = "Profit target of bracket B2, in ticks. Shown in the Bracket row.", GroupName = "3. Offsets & Thresholds", Order = 4)]  public int B2ProfitTicks { get; set; }
		[Range(1, 500)] [Display(Name = "B2 SL ticks", Description = "Stop of bracket B2, in ticks. B2 is suggested when the ATR fits within it.", GroupName = "3. Offsets & Thresholds", Order = 5)]  public int B2StopTicks { get; set; }
		[Range(0, 100)] [Display(Name = "B2 contracts", Description = "Contracts traded with B2. 0 skips this bracket.", GroupName = "3. Offsets & Thresholds", Order = 6)] public int B2Contracts { get; set; }
		[Range(1, 500)] [Display(Name = "B3 PT ticks", Description = "Profit target of bracket B3, in ticks. Shown in the Bracket row.", GroupName = "3. Offsets & Thresholds", Order = 7)]  public int B3ProfitTicks { get; set; }
		[Range(1, 500)] [Display(Name = "B3 SL ticks", Description = "Stop of bracket B3, in ticks. B3 is suggested when the ATR fits within it.", GroupName = "3. Offsets & Thresholds", Order = 8)]  public int B3StopTicks { get; set; }
		[Range(0, 100)] [Display(Name = "B3 contracts", Description = "Contracts traded with B3. 0 skips this bracket.", GroupName = "3. Offsets & Thresholds", Order = 9)] public int B3Contracts { get; set; }
		[Range(1, 500)] [Display(Name = "B4 PT ticks", Description = "Profit target of bracket B4, in ticks. Shown in the Bracket row.", GroupName = "3. Offsets & Thresholds", Order = 10)]  public int B4ProfitTicks { get; set; }
		[Range(1, 500)] [Display(Name = "B4 SL ticks", Description = "Stop of bracket B4, in ticks. Above this ATR the box shows NB (no bracket).", GroupName = "3. Offsets & Thresholds", Order = 11)]  public int B4StopTicks { get; set; }
		[Range(0, 100)] [Display(Name = "B4 contracts", Description = "Contracts traded with B4. 0 skips this bracket.", GroupName = "3. Offsets & Thresholds", Order = 12)] public int B4Contracts { get; set; }

		#endregion
	}
}
