// =========================================================================================
// Tool Name:    icPA - Bar Inspector
// Class:        icPABarInspector
// Category:     Indicator
// Version:      1.2.1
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
// Description:  Replaces NinjaTrader's middle-click mini Data Box with a PATS data box for the
//               bar under the mouse: OHLC, volume, duration, bar size, signal risk, ATR-based
//               bracket with risk at sizing, and distance to the EMA. Boxes can be pinned.
//
// Changelog:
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
#endregion

namespace NinjaTrader.NinjaScript.Indicators.icPA
{
	public class icPABarInspector : Indicator
	{
		public enum BarInspectorTrigger { Hover, MiddleClick }
		public enum BarInspectorTheme { Auto, Light, Dark }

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
			public bool HasClose;
			public SharpDX.RectangleF CloseRect;

			// Cached content: a closed bar never changes, so it is built once.
			public BoxContent Content;
			public SharpDX.Size2F Size;
			public bool IsFinal;
		}

		private class ThemeBrushes
		{
			public D2D.SolidColorBrush Bg, Border, Text, Muted, Line;

			public void Dispose()
			{
				DisposeOne(ref Bg);
				DisposeOne(ref Border);
				DisposeOne(ref Text);
				DisposeOne(ref Muted);
				DisposeOne(ref Line);
			}
		}

		#endregion

		#region Fields

		private ATR atr;
		private EMA ema;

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
		private bool pinnedThisPress;          // a pin/unpin already happened during this middle press
		private ChartScale lastScale;          // price scale from the last render, for the bar hit test
		private const float HitTolerancePx = 3f;

		private readonly List<PinnedBox> pins = new List<PinnedBox>();
		private readonly List<SharpDX.RectangleF> placedRects = new List<SharpDX.RectangleF>();

		// Live box cache
		private BoxContent liveContent;
		private SharpDX.Size2F liveSize;
		private int liveContentIdx = -1;
		private bool liveIsFinal;

		// SharpDX resources: created in OnRenderTargetChanged, never in OnRender
		private ThemeBrushes lightBrushes, darkBrushes;
		private D2D.SolidColorBrush pillTextBrush;
		private readonly D2D.SolidColorBrush[] pillBrushes = new D2D.SolidColorBrush[5];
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

				AtrPeriod = 14;
				EmaPeriod = 21;
				SignalExtraTicks = 2;

				B1ProfitTicks = 4;  B1StopTicks = 8;  B1Contracts = 3;
				B2ProfitTicks = 6;  B2StopTicks = 12; B2Contracts = 2;
				B3ProfitTicks = 8;  B3StopTicks = 16; B3Contracts = 1;
				B4ProfitTicks = 10; B4StopTicks = 20; B4Contracts = 1;

				Theme = BarInspectorTheme.Auto;
				FontSize = 15;
				BoxOpacity = 95;
			}
			else if (State == State.DataLoaded)
			{
				atr = ATR(AtrPeriod);
				ema = EMA(EmaPeriod);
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
			if (ema != null) { double m = ema[0]; }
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

		// Converts the mouse position to device pixels and finds the bar under it.
		// The mouse must be on the bar itself: within its slot left-to-right and
		// between its high and low (plus a few pixels for tiny bars and dojis).
		private bool TryGetBar(MouseEventArgs e, out int idx)
		{
			idx = -1;
			if (attachedControl == null || attachedPanel == null || ChartBars == null || Bars == null)
				return false;

			System.Windows.Point p = e.GetPosition(attachedPanel as IInputElement);
			int x = ChartingExtensions.ConvertToHorizontalPixels(p.X, attachedControl.PresentationSource);
			int y = ChartingExtensions.ConvertToVerticalPixels(p.Y, attachedControl.PresentationSource);
			mousePx = new System.Windows.Point(x, y);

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

		private void OnPanelMouseMove(object sender, MouseEventArgs e)
		{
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

			// Left button: only the X on a pinned box. Everything else is left to NinjaTrader.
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
				return;
			}

			if (e.ChangedButton != MouseButton.Middle)
				return;

			pinnedThisPress = false;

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

			c.Header = t.ToString("M/d/yyyy  HH:mm:ss.fff", Inv) + "  ·  " + BarsPeriod.ToString();

			// Bar section
			c.Rows.Add(new Row { IsSection = true, Label = "Bar" });
			c.Rows.Add(new Row { Label = "O / H", Value = mi.FormatPrice(o) + " / " + mi.FormatPrice(h) });
			c.Rows.Add(new Row { Label = "L / C", Value = mi.FormatPrice(l) + " / " + mi.FormatPrice(cl) });
			c.Rows.Add(new Row { Label = "Volume", Value = vol.ToString("N0", Inv) });

			string duration = "n/a";
			if (i > 0 && !Bars.IsFirstBarOfSessionByIndex(i))
				duration = FormatDuration(t - Bars.GetTime(i - 1));
			c.Rows.Add(new Row { Label = "Duration", Value = duration });

			// PATS section
			c.Rows.Add(new Row { IsSection = true, Label = "PATS" });

			int barTicks = (int)Math.Round((h - l) / tick);
			double riskOne = (barTicks + SignalExtraTicks) * tickValue;
			c.Rows.Add(new Row { Label = "Bar size", Value = barTicks.ToString(Inv) + " ticks" });
			c.Rows.Add(new Row { Label = "Risk if signal (1 ct)", Value = Money(riskOne) });

			// ATR -> bracket
			int bracket = -2; // -2 unknown, -1 NB, 0..3
			if (atr != null && atr.Value.IsValidDataPointAt(i))
			{
				double atrPts = atr.Value.GetValueAt(i);
				double atrTicks = atrPts / tick;
				bracket = PickBracket(atrTicks);
				string bName = bracket >= 0 ? BracketNames[bracket] : "NB";
				c.Rows.Add(new Row
				{
					Label = "ATR → bracket",
					Value = atrPts.ToString("0.00", Inv) + " (" + atrTicks.ToString("0.#", Inv) + " ticks) → " + bName,
					Pill = bracket >= 0 ? bracket : 4
				});
			}
			else
			{
				c.Rows.Add(new Row { Label = "ATR → bracket", Value = "n/a" });
			}

			// Risk at sizing
			string sizing;
			if (bracket >= 0)
			{
				int contracts = BracketContracts(bracket);
				sizing = BracketNames[bracket] + " × " + contracts.ToString(Inv) + " ct = " + Money(riskOne * contracts);
			}
			else
				sizing = bracket == -1 ? "NB" : "n/a";
			c.Rows.Add(new Row { Label = "Risk at sizing", Value = sizing });

			// Distance to EMA from the nearest extreme
			string emaText = "n/a";
			if (ema != null && ema.Value.IsValidDataPointAt(i))
			{
				double e = ema.Value.GetValueAt(i);
				if (l > e)
					emaText = "+" + ((int)Math.Round((l - e) / tick)).ToString(Inv) + " ticks above";
				else if (h < e)
					emaText = ((int)Math.Round((e - h) / tick)).ToString(Inv) + " ticks below";
				else
					emaText = "Touching EMA";
			}
			c.Rows.Add(new Row { Label = "EMA(" + EmaPeriod.ToString(Inv) + ") distance", Value = emaText });

			return c;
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
			if (fmtBody == null || lightBrushes == null || darkBrushes == null || pillTextBrush == null)
				return;

			ThemeBrushes tb = IsDarkTheme() ? darkBrushes : lightBrushes;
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

					bool above = yHigh - 30f - size.Height >= top + 4f;
					float bx = Clamp(barX - size.Width / 2f, left + 4f, right - size.Width - 4f);
					float by = above ? yHigh - 30f - size.Height : yLow + 30f;

					var rect = new SharpDX.RectangleF(bx, by, size.Width, size.Height);
					for (int n = 0; n < 12 && OverlapsPlaced(rect); n++)
					{
						by += above ? -(size.Height + 8f) : (size.Height + 8f);
						rect = new SharpDX.RectangleF(bx, by, size.Width, size.Height);
					}
					placedRects.Add(rect);

					// Connector from the bar to the box
					float anchorY = above ? yHigh - 3f : yLow + 3f;
					float boxEdgeY = above ? by + size.Height : by;
					float lineX = Clamp(barX, bx + 6f, bx + size.Width - 6f);
					RenderTarget.DrawLine(new SharpDX.Vector2(barX, anchorY), new SharpDX.Vector2(lineX, boxEdgeY), tb.Line, 1f);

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
			DrawText(c.Header, fmtHeader, tb.Text, x + Pad, cy, HeaderH);

			if (pin != null)
			{
				const float s = 9f;
				float cx = x + w - Pad - s;
				float ccy = cy + (HeaderH - s) / 2f;
				RenderTarget.DrawLine(new SharpDX.Vector2(cx, ccy), new SharpDX.Vector2(cx + s, ccy + s), tb.Muted, 1.5f);
				RenderTarget.DrawLine(new SharpDX.Vector2(cx + s, ccy), new SharpDX.Vector2(cx, ccy + s), tb.Muted, 1.5f);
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
					DrawText(r.Label, fmtSection, tb.Muted, x + Pad, cy + 2f, SectionH);
					cy += SectionH;
					firstSection = false;
					continue;
				}

				DrawText(r.Label, fmtBody, tb.Muted, x + Pad, cy, RowH);

				string v = r.Value ?? "";
				float vw = TextWidth(v, fmtBody);
				if (r.Pill >= 0 && r.Pill < pillBrushes.Length && pillBrushes[r.Pill] != null)
				{
					float px = x + w - Pad - vw - PillPad * 2f;
					var pill = new D2D.RoundedRectangle
					{
						Rect = new SharpDX.RectangleF(px, cy + 2f, vw + PillPad * 2f, RowH - 4f),
						RadiusX = 5f, RadiusY = 5f
					};
					RenderTarget.FillRoundedRectangle(pill, pillBrushes[r.Pill]);
					DrawText(v, fmtBody, pillTextBrush, px + PillPad, cy, RowH);
				}
				else
				{
					DrawText(v, fmtBody, tb.Text, x + w - Pad - vw, cy, RowH);
				}
				cy += RowH;
			}
		}

		private bool IsDarkTheme()
		{
			if (Theme == BarInspectorTheme.Dark) return true;
			if (Theme == BarInspectorTheme.Light) return false;

			var scb = ChartControl != null && ChartControl.Properties != null
				? ChartControl.Properties.ChartBackground as System.Windows.Media.SolidColorBrush
				: null;
			if (scb == null)
				return true;
			System.Windows.Media.Color col = scb.Color;
			double lum = (0.299 * col.R + 0.587 * col.G + 0.114 * col.B) / 255.0;
			return lum < 0.5;
		}

		private static SharpDX.Color4 Hex(string hex, float alpha = 1f)
		{
			int v = Convert.ToInt32(hex.TrimStart('#'), 16);
			return new SharpDX.Color4(((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f, alpha);
		}

		// Creates every SharpDX resource. Called from OnRenderTargetChanged only.
		// Both theme sets are built so Auto can follow the chart background without re-creating anything.
		private void CreateResources()
		{
			var factory = NinjaTrader.Core.Globals.DirectWriteFactory;
			fmtBody = new DW.TextFormat(factory, "Segoe UI", DW.FontWeight.Normal, DW.FontStyle.Normal, FontSize)
				{ WordWrapping = DW.WordWrapping.NoWrap };
			fmtHeader = new DW.TextFormat(factory, "Segoe UI", DW.FontWeight.SemiBold, DW.FontStyle.Normal, FontSize + 1)
				{ WordWrapping = DW.WordWrapping.NoWrap };
			fmtSection = new DW.TextFormat(factory, "Segoe UI", DW.FontWeight.Normal, DW.FontStyle.Normal, Math.Max(8, FontSize - 1))
				{ WordWrapping = DW.WordWrapping.NoWrap };

			float a = BoxOpacity / 100f;

			darkBrushes = new ThemeBrushes
			{
				Bg = new D2D.SolidColorBrush(RenderTarget, Hex("#2A2C30", a)),
				Border = new D2D.SolidColorBrush(RenderTarget, Hex("#4C4F57")),
				Text = new D2D.SolidColorBrush(RenderTarget, Hex("#E8E6E1")),
				Muted = new D2D.SolidColorBrush(RenderTarget, Hex("#A09C94")),
				Line = new D2D.SolidColorBrush(RenderTarget, Hex("#A09C94", 0.6f))
			};

			lightBrushes = new ThemeBrushes
			{
				Bg = new D2D.SolidColorBrush(RenderTarget, Hex("#FAF8F5", a)),
				Border = new D2D.SolidColorBrush(RenderTarget, Hex("#D9D4CC")),
				Text = new D2D.SolidColorBrush(RenderTarget, Hex("#2F2F2F")),
				Muted = new D2D.SolidColorBrush(RenderTarget, Hex("#8C877F")),
				Line = new D2D.SolidColorBrush(RenderTarget, Hex("#8C877F", 0.6f))
			};

			// Pastel bracket pills (B1..B4, NB) with dark text in both themes
			pillBrushes[0] = new D2D.SolidColorBrush(RenderTarget, Hex("#CDEBD9")); // B1 mint
			pillBrushes[1] = new D2D.SolidColorBrush(RenderTarget, Hex("#CFE1F5")); // B2 sky
			pillBrushes[2] = new D2D.SolidColorBrush(RenderTarget, Hex("#E0D8F3")); // B3 lavender
			pillBrushes[3] = new D2D.SolidColorBrush(RenderTarget, Hex("#F8DFC9")); // B4 peach
			pillBrushes[4] = new D2D.SolidColorBrush(RenderTarget, Hex("#F5C9C9")); // NB rose
			pillTextBrush = new D2D.SolidColorBrush(RenderTarget, Hex("#2B2B2B"));
		}

		private void DisposeBrushes()
		{
			if (lightBrushes != null) { lightBrushes.Dispose(); lightBrushes = null; }
			if (darkBrushes != null) { darkBrushes.Dispose(); darkBrushes = null; }
			DisposeOne(ref pillTextBrush);
			for (int i = 0; i < pillBrushes.Length; i++)
				DisposeOne(ref pillBrushes[i]);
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

		[Display(Name = "Trigger mode", Description = "Middle-click: hold the middle mouse button on a bar (replaces NinjaTrader's mini Data Box). Hover: rest the mouse on a bar.", GroupName = "1. General", Order = 1)]
		public BarInspectorTrigger Trigger { get; set; }

		[Range(0.5, 10.0)]
		[Display(Name = "Hover delay (seconds)", Description = "Hover mode only: how long the mouse must rest on a bar before its box appears.", GroupName = "1. General", Order = 2)]
		public double HoverDelaySeconds { get; set; }

		[Display(Name = "Enable pinning", Description = "Ctrl + middle-click on a bar pins its box; again to unpin. Each pinned box also has an X.", GroupName = "1. General", Order = 3)]
		public bool EnablePinning { get; set; }

		[Range(1, 500)]
		[Display(Name = "ATR period", Description = "Period of the ATR used to suggest a bracket.", GroupName = "1. General", Order = 4)]
		public int AtrPeriod { get; set; }

		[Range(1, 500)]
		[Display(Name = "EMA period", Description = "Period of the EMA used for the distance row.", GroupName = "1. General", Order = 5)]
		public int EmaPeriod { get; set; }

		[Range(0, 20)]
		[Display(Name = "Signal risk extra ticks (entry + stop)", Description = "Ticks added to the bar size for the risk: 1 for the entry beyond the bar plus 1 for the stop beyond the other end.", GroupName = "1. General", Order = 6)]
		public int SignalExtraTicks { get; set; }

		[Range(1, 500)] [Display(Name = "B1 PT ticks", Description = "Profit target of bracket B1, in ticks.", GroupName = "3. Offsets & Thresholds", Order = 1)]  public int B1ProfitTicks { get; set; }
		[Range(1, 500)] [Display(Name = "B1 SL ticks", Description = "Stop of bracket B1, in ticks. B1 is suggested when the ATR fits within it.", GroupName = "3. Offsets & Thresholds", Order = 2)]  public int B1StopTicks { get; set; }
		[Range(0, 100)] [Display(Name = "B1 contracts", Description = "Contracts traded with B1. 0 skips this bracket.", GroupName = "3. Offsets & Thresholds", Order = 3)] public int B1Contracts { get; set; }
		[Range(1, 500)] [Display(Name = "B2 PT ticks", Description = "Profit target of bracket B2, in ticks.", GroupName = "3. Offsets & Thresholds", Order = 4)]  public int B2ProfitTicks { get; set; }
		[Range(1, 500)] [Display(Name = "B2 SL ticks", Description = "Stop of bracket B2, in ticks. B2 is suggested when the ATR fits within it.", GroupName = "3. Offsets & Thresholds", Order = 5)]  public int B2StopTicks { get; set; }
		[Range(0, 100)] [Display(Name = "B2 contracts", Description = "Contracts traded with B2. 0 skips this bracket.", GroupName = "3. Offsets & Thresholds", Order = 6)] public int B2Contracts { get; set; }
		[Range(1, 500)] [Display(Name = "B3 PT ticks", Description = "Profit target of bracket B3, in ticks.", GroupName = "3. Offsets & Thresholds", Order = 7)]  public int B3ProfitTicks { get; set; }
		[Range(1, 500)] [Display(Name = "B3 SL ticks", Description = "Stop of bracket B3, in ticks. B3 is suggested when the ATR fits within it.", GroupName = "3. Offsets & Thresholds", Order = 8)]  public int B3StopTicks { get; set; }
		[Range(0, 100)] [Display(Name = "B3 contracts", Description = "Contracts traded with B3. 0 skips this bracket.", GroupName = "3. Offsets & Thresholds", Order = 9)] public int B3Contracts { get; set; }
		[Range(1, 500)] [Display(Name = "B4 PT ticks", Description = "Profit target of bracket B4, in ticks.", GroupName = "3. Offsets & Thresholds", Order = 10)]  public int B4ProfitTicks { get; set; }
		[Range(1, 500)] [Display(Name = "B4 SL ticks", Description = "Stop of bracket B4, in ticks. Above this ATR the box shows NB (no bracket).", GroupName = "3. Offsets & Thresholds", Order = 11)]  public int B4StopTicks { get; set; }
		[Range(0, 100)] [Display(Name = "B4 contracts", Description = "Contracts traded with B4. 0 skips this bracket.", GroupName = "3. Offsets & Thresholds", Order = 12)] public int B4Contracts { get; set; }

		[Display(Name = "Theme", Description = "Box colours. Auto picks Light or Dark from the chart background.", GroupName = "2. Visuals", Order = 1)]
		public BarInspectorTheme Theme { get; set; }

		[Range(8, 24)]
		[Display(Name = "Font size", Description = "Text size of the box.", GroupName = "2. Visuals", Order = 2)]
		public int FontSize { get; set; }

		[Range(30, 100)]
		[Display(Name = "Box opacity (%)", Description = "Opacity of the box background.", GroupName = "2. Visuals", Order = 3)]
		public int BoxOpacity { get; set; }

		#endregion
	}
}
