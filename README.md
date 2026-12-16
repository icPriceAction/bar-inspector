# icPA - Bar Inspector for NinjaTrader 8

[![NinjaTrader 8](https://img.shields.io/badge/Platform-NinjaTrader%208-black.svg)](https://ninjatrader.com)
[![License: Personal Use](https://img.shields.io/badge/License-Personal%20Use-6E6E6E.svg)](#license)
[![YouTube Guide](https://img.shields.io/badge/YouTube-Watch%20Walkthrough-red.svg)](https://youtu.be/4we34iKDiMo)
[![Website](https://img.shields.io/badge/Website-icpriceaction.com-111213.svg)](https://icpriceaction.com)
[![Buy Me a Coffee](https://img.shields.io/badge/Support-Buy%20Me%20a%20Coffee-FFDD00?logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/icpriceaction)

A specialized Indicator engineered for Price Action day trading. It replaces NinjaTrader's middle-click mini Data Box with a data box for the bar under your mouse: bar data and anatomy, risk at your position size (one contract, fixed contracts or ATR-based brackets), and context such as ATR and distance to a moving average.

---

## 📺 Video Walkthrough & Setup

Watch the complete breakdown of parameters, price action context, and chart examples on YouTube:

[![Watch the Video](assets/preview.png)](https://youtu.be/4we34iKDiMo)

> **[▶ Click here to watch the full YouTube walkthrough](https://youtu.be/4we34iKDiMo)**

---

## ☕ Support the Project

All tools by **icPriceAction** are **100% free and open-source for personal trading use**. There are no paywalls, subscriptions, or locked features and there never will be!

Developing, optimizing for zero latency on multiple charts/instruments, and maintaining documentation and releases takes a **considerable amount of personal time and ongoing effort**. 

If this tool saves you screen time, improves your execution, or cleans up your charts, buying a coffee is the best way to support continued development:

<p align="left">
  <a href="https://buymeacoffee.com/icpriceaction" target="_blank">
    <img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" width="190">
  </a>
</p>

> **[☕ Support Development on Buy Me a Coffee](https://buymeacoffee.com/icpriceaction)**

## 🆕 What's New in v1.3.0

- **Sections you can switch off:** Bar, Risk and Context each have their own setting, so the box works for any trader, not only PATS. The "PATS" heading is now "Risk".
- **Bar size in ticks and points** now sits in the Bar section, with optional anatomy rows (body, upper and lower wick, where the bar closed in its range) and relative volume on the Volume row.
- **Sizing mode:** Off (1 contract), Fixed contracts, or Brackets. The Bracket row now shows the target and stop (e.g. B2 · PT 6 / SL 12).
- **Optional commission:** enter your own round-trip commission per contract and it is added to the risk rows. Leave it at 0 to ignore it.
- **Context section:** ATR, bar size vs ATR, and distance to an EMA, SMA or WMA of your chosen period.
- **Custom theme** with 12 colour settings, plus font family, 12h/24h time and date format options.
- **Movable pinned boxes:** left-drag a pinned box to move it, double-click to reset it, and Ctrl + Shift + middle-click to clear all pins.

---

## ⚡ Key Features

- **Data box on demand:** Hold the middle mouse button on a bar to see its time, OHLC, volume (with relative volume), duration, bar size in ticks and points, and optionally its body, wicks and close position in the range.
- **Risk at your size:** Risk if signal (bar + 2 ticks) for 1 contract, plus risk at a fixed contract count or at the bracket picked by ATR (smallest of B1–B4 whose stop covers the ATR, or NB when none does). Optional commission included.
- **Context at a glance:** ATR, bar size as a multiple of ATR, and distance from the bar's nearest extreme to an EMA, SMA or WMA (or "Touching").
- **Replaces NinjaTrader's mini Data Box:** In middle-click mode NinjaTrader's own box is suppressed, and the box only opens with the mouse on the bar itself. A hover mode with an adjustable delay is also available.
- **Pin, move and compare:** Ctrl + middle-click pins a bar's box (again to unpin). Pinned boxes move with their bar, can be dragged anywhere, and each has an X to close it.
- **PATS & Context Aligned:** Designed for Price Action principles (Mack / Thomas Wade) and disciplined futures execution.
- **Zero Chart Lag:** Native C# execution optimized to prevent UI freezes on high-frequency 2000-tick ES/MES charts.
- **Clean Visuals:** Complementary default palette that preserves candlestick clarity without chart clutter.
- **Fully Customizable:** Configure the trigger, sections, sizing, periods, bracket stops and theme colours via the native NT8 settings panel.

---

## ⚠️ Prerequisites & Data Requirements

- Works on any chart and any bar type (tick, minute, range, etc.). No Tick Replay or Level 2 data needed.
- Dollar risk uses the instrument's own tick value, so ES, MES, NQ, MNQ and other futures work without changes.
- Chart-only: the indicator draws nothing when used in the Market Analyzer or a strategy.
- Pinned boxes are not saved: they clear when the chart reloads, a setting changes or the workspace closes.

---

## 📥 Installation Guide

1. Head to the **[Releases](https://github.com/icPriceAction/bar-inspector/releases)** tab of this repository.
2. Download the latest release `.zip` file.
   - *Note: Do NOT extract or unzip the file.*
3. Open **NinjaTrader 8**.
4. In the Control Center, navigate to:
   `Tools` ➔ `Import` ➔ `NinjaScript Add-On...`
5. Select the downloaded `.zip` file and click **Open**.
6. A success dialog will appear confirming the tool has been imported.
7. Open any chart, press `Ctrl + I`, find **icPA - Bar Inspector** in the **icPA** folder, and add it.

---

## ⚙️ Parameters & Configuration

| Parameter | Group | Type | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| Trigger mode | 1. General | MiddleClick / Hover | MiddleClick | MiddleClick: hold the middle mouse button on a bar (replaces NinjaTrader's mini Data Box). Hover: rest the mouse on a bar. |
| Hover delay (seconds) | 1. General | Number (0.5–10) | 3.0 | Hover mode only: how long the mouse must rest on a bar before its box appears. |
| Enable pinning | 1. General | On / Off | On | Ctrl + middle-click on a bar pins its box; again to unpin. Ctrl + Shift + middle-click clears all. Left-drag moves a pinned box; double-click resets it. |
| Show Bar section | 1. General | On / Off | On | OHLC, volume, duration and bar size. |
| Show bar anatomy | 1. General | On / Off | On | Body, wicks and where the bar closed in its range (part of the Bar section). |
| Show Risk section | 1. General | On / Off | On | Risk if signal and risk at your sizing. |
| Show Context section | 1. General | On / Off | On | ATR, bar size vs ATR and distance to the moving average. |
| Sizing mode | 1. General | Off / FixedContracts / Brackets | Brackets | Off: risk for 1 contract only. FixedContracts: also risk at the contracts below. Brackets: bracket picked by ATR, with risk at its contracts. |
| Fixed contracts | 1. General | Integer (1–1000) | 1 | Contracts used for the risk row in FixedContracts sizing mode. |
| Round-trip commission per contract ($) | 1. General | Number (0–1000) | 0.00 | Your own commission, added to the risk rows. 0 turns it off. |
| ATR period | 1. General | Integer (1–500) | 14 | Period of the ATR used for the Context section and bracket sizing. |
| MA type | 1. General | EMA / SMA / WMA | EMA | Moving average used for the distance row. |
| MA period | 1. General | Integer (1–500) | 21 | Period of the moving average used for the distance row. |
| Relative volume lookback (bars) | 1. General | Integer (0–500) | 20 | Volume is compared with the average of this many previous bars. 0 turns it off. |
| Signal risk extra ticks (entry + stop) | 1. General | Integer (0–20) | 2 | Ticks added to the bar size for the risk: 1 for the entry beyond the bar plus 1 for the stop beyond the other end. |
| Theme | 2. Visuals | Auto / Light / Dark / Custom | Auto | Box colours. Auto picks Light or Dark from the chart background. Custom uses the colours below. |
| Font family | 2. Visuals | Text | Segoe UI | Font used in the box, e.g. Segoe UI or Consolas. |
| Font size | 2. Visuals | Integer (8–24) | 15 | Text size of the box. |
| Box opacity (%) | 2. Visuals | Integer (30–100) | 95 | Opacity of the box background. |
| Time format | 2. Visuals | Hours24 / Hours12 | Hours24 | 24-hour or 12-hour time in the header. |
| Date format | 2. Visuals | MonthDayYear / DayMonthYear / YearMonthDay | MonthDayYear | Date format in the header. |
| Custom: background | 2. Visuals | Colour | Light theme | Custom theme only. |
| Custom: border | 2. Visuals | Colour | Light theme | Custom theme only. Border of pinned boxes. |
| Custom: label text | 2. Visuals | Colour | Light theme | Custom theme only. Row labels and the X. |
| Custom: value text | 2. Visuals | Colour | Light theme | Custom theme only. Values and the header. |
| Custom: section heading | 2. Visuals | Colour | Light theme | Custom theme only. Bar, Risk and Context headings. |
| Custom: connector line | 2. Visuals | Colour | Light theme | Custom theme only. Line from a pinned box to its bar, and section dividers. |
| Custom: B1 / B2 / B3 / B4 / NB pill | 2. Visuals | Colour | Pastel green, blue, lavender, peach, rose | Custom theme only. Background of the bracket pill. |
| Custom: pill text | 2. Visuals | Colour | Dark grey | Custom theme only. |
| B1 PT ticks | 3. Offsets & Thresholds | Integer (1–500) | 4 | Profit target of bracket B1, in ticks. Shown in the Bracket row. |
| B1 SL ticks | 3. Offsets & Thresholds | Integer (1–500) | 8 | Stop of bracket B1, in ticks. B1 is suggested when the ATR fits within it. |
| B1 contracts | 3. Offsets & Thresholds | Integer (0–100) | 3 | Contracts traded with B1. 0 skips this bracket. |
| B2 PT ticks | 3. Offsets & Thresholds | Integer (1–500) | 6 | Profit target of bracket B2, in ticks. Shown in the Bracket row. |
| B2 SL ticks | 3. Offsets & Thresholds | Integer (1–500) | 12 | Stop of bracket B2, in ticks. B2 is suggested when the ATR fits within it. |
| B2 contracts | 3. Offsets & Thresholds | Integer (0–100) | 2 | Contracts traded with B2. 0 skips this bracket. |
| B3 PT ticks | 3. Offsets & Thresholds | Integer (1–500) | 8 | Profit target of bracket B3, in ticks. Shown in the Bracket row. |
| B3 SL ticks | 3. Offsets & Thresholds | Integer (1–500) | 16 | Stop of bracket B3, in ticks. B3 is suggested when the ATR fits within it. |
| B3 contracts | 3. Offsets & Thresholds | Integer (0–100) | 1 | Contracts traded with B3. 0 skips this bracket. |
| B4 PT ticks | 3. Offsets & Thresholds | Integer (1–500) | 10 | Profit target of bracket B4, in ticks. Shown in the Bracket row. |
| B4 SL ticks | 3. Offsets & Thresholds | Integer (1–500) | 20 | Stop of bracket B4, in ticks. Above this ATR the box shows NB (no bracket). |
| B4 contracts | 3. Offsets & Thresholds | Integer (0–100) | 1 | Contracts traded with B4. 0 skips this bracket. |

---

## 📝 Changelog

- **v1.3.0** (2026-12-16) - Bar, Risk and Context sections can each be switched off; PATS heading renamed Risk. Bar size moved to the Bar section in ticks and points, with optional anatomy rows and relative volume. Sizing mode (Off, Fixed contracts, Brackets); Bracket row shows PT and SL. Optional commission per contract. Context section with ATR, size vs ATR and EMA/SMA/WMA distance. Custom theme with 12 colours; font family, time and date format. Pinned boxes can be dragged (double-click resets); Ctrl + Shift + middle-click clears all pins.
- **v1.2.1** (2026-12-15) - Initial public release. Cleaned and optimized by icPriceAction: rendering resources cached outside the render loop, box content cached once a bar has closed, safer cleanup when the indicator is removed, and settings regrouped with descriptions.
- **v1.2.0** (2026-12-06) - Pinning moved to Ctrl + middle-click, which also unpins; the left button is no longer used, so Ctrl + left-drag moves the chart again. The box only opens with the mouse on the bar (between its high and low). "Pin key" setting removed.
- **v1.1.0** (2026-12-05) - Defaults changed to middle-click trigger, font size 15 and opacity 95. Moved into the icPA folder.
- **v1.0.1** (2026-12-05) - Compile fixes.
- **v1.0.0** (2026-12-05) - First build: PATS data box on middle-click or hover, ATR-based B1–B4 bracket with risk at sizing, EMA distance, pinned boxes, Light/Dark/Auto themes.

---

## 🐛 Bug Reports & Feature Requests

Found an issue or have an enhancement idea?
Please submit an issue on the [Issues tab](https://github.com/icPriceAction/bar-inspector/issues).

---

## License

Free for personal trading use. Commercial resale, redistribution, or repackaging is strictly prohibited. See [LICENSE](LICENSE).

---

## ⚖️ Disclaimer

Futures trading involves substantial risk of loss and is not suitable for every investor. All indicators, drawing tools, strategies, and documentation provided by **icPriceAction** are for educational and analytical purposes only. Nothing herein constitutes financial or investment advice. Automated strategies can lose money and may behave differently in live markets than in simulation or backtests.

NinjaTrader® is a registered trademark of NinjaTrader, LLC. icPriceAction is an independent developer with no official affiliation to NinjaTrader, LLC.