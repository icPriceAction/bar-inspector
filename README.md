# icPA - Bar Inspector for NinjaTrader 8

[![NinjaTrader 8](https://img.shields.io/badge/Platform-NinjaTrader%208-black.svg)](https://ninjatrader.com)
[![License: Personal Use](https://img.shields.io/badge/License-Personal%20Use-6E6E6E.svg)](#license)
[![YouTube Guide](https://img.shields.io/badge/YouTube-Watch%20Walkthrough-red.svg)](https://youtube.com/@icPriceAction)
[![Website](https://img.shields.io/badge/Website-icpriceaction.com-111213.svg)](https://icpriceaction.com)
[![Buy Me a Coffee](https://img.shields.io/badge/Support-Buy%20Me%20a%20Coffee-FFDD00?logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/icpriceaction)

A specialized Indicator engineered for Price Action day trading. It replaces NinjaTrader's middle-click mini Data Box with a PATS data box for the bar under your mouse: bar size, risk if signal, the ATR-based bracket with its risk at your sizing, and distance to the EMA.

---

## 📺 Video Walkthrough & Setup

Watch the complete breakdown of parameters, price action context, and chart examples on YouTube:

[![Watch the Video](assets/preview.png)](https://youtube.com/@icPriceAction)

> **[▶ Click here to watch the full YouTube walkthrough](https://youtube.com/@icPriceAction)**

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

---

## ⚡ Key Features

- **PATS data box on demand:** Hold the middle mouse button on a bar to see its time, OHLC, volume, duration, bar size in ticks, risk if signal (bar + 2 ticks) for 1 contract, the suggested bracket from ATR(14), the risk at that bracket's contract count, and the distance from the bar's nearest extreme to EMA(21) (or "Touching EMA").
- **Replaces NinjaTrader's mini Data Box:** In middle-click mode NinjaTrader's own box is suppressed. The box only opens when the mouse is on the bar itself, between its high and low. A hover mode with a configurable delay is also available.
- **Pin and compare:** Ctrl + middle-click pins a bar's box to the chart (again to unpin). Pin as many as you like; each pinned box moves with its bar and has an X to close it.
- **Bracket rule built in:** Picks the smallest of four brackets (B1–B4) whose stop covers the ATR in ticks, or shows NB (no bracket) when the ATR exceeds B4. Stops and contracts are fully configurable.
- **PATS & Context Aligned:** Designed for Price Action principles (Mack / Thomas Wade) and disciplined futures execution.
- **Zero Chart Lag:** Native C# execution optimized to prevent UI freezes on high-frequency 2000-tick ES/MES charts.
- **Clean Visuals:** Complementary default palette that preserves candlestick clarity without chart clutter.
- **Fully Customizable:** Configure the trigger, theme, periods, bracket stops and contract sizing via the native NT8 settings panel.

---

## ⚠️ Prerequisites & Data Requirements

- Works on any chart and any bar type (tick, minute, range, etc.). No Tick Replay or Level 2 data needed.
- Dollar risk uses the instrument's own tick value, so ES, MES, NQ and MNQ work without changes.
- Chart-only: the indicator draws nothing when used in the Market Analyzer or a strategy.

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
| Trigger mode | 1. General | Middle-click / Hover | Middle-click | Middle-click: hold the middle mouse button on a bar (replaces NinjaTrader's mini Data Box). Hover: rest the mouse on a bar. |
| Hover delay (seconds) | 1. General | Number (0.5–10) | 3.0 | Hover mode only: how long the mouse must rest on a bar before its box appears. |
| Enable pinning | 1. General | On / Off | On | Ctrl + middle-click on a bar pins its box; again to unpin. Each pinned box also has an X. |
| ATR period | 1. General | Integer (1–500) | 14 | Period of the ATR used to suggest a bracket. |
| EMA period | 1. General | Integer (1–500) | 21 | Period of the EMA used for the distance row. |
| Signal risk extra ticks (entry + stop) | 1. General | Integer (0–20) | 2 | Ticks added to the bar size for the risk: 1 for the entry beyond the bar plus 1 for the stop beyond the other end. |
| Theme | 2. Visuals | Auto / Light / Dark | Auto | Box colours. Auto picks Light or Dark from the chart background. |
| Font size | 2. Visuals | Integer (8–24) | 15 | Text size of the box. |
| Box opacity (%) | 2. Visuals | Integer (30–100) | 95 | Opacity of the box background. |
| B1 PT ticks | 3. Offsets & Thresholds | Integer (1–500) | 4 | Profit target of bracket B1, in ticks. Stored with the bracket; not used in the box calculations. |
| B1 SL ticks | 3. Offsets & Thresholds | Integer (1–500) | 8 | Stop of bracket B1, in ticks. B1 is suggested when the ATR fits within it. |
| B1 contracts | 3. Offsets & Thresholds | Integer (0–100) | 3 | Contracts traded with B1. 0 skips this bracket. |
| B2 PT ticks | 3. Offsets & Thresholds | Integer (1–500) | 6 | Profit target of bracket B2, in ticks. Stored with the bracket; not used in the box calculations. |
| B2 SL ticks | 3. Offsets & Thresholds | Integer (1–500) | 12 | Stop of bracket B2, in ticks. B2 is suggested when the ATR fits within it. |
| B2 contracts | 3. Offsets & Thresholds | Integer (0–100) | 2 | Contracts traded with B2. 0 skips this bracket. |
| B3 PT ticks | 3. Offsets & Thresholds | Integer (1–500) | 8 | Profit target of bracket B3, in ticks. Stored with the bracket; not used in the box calculations. |
| B3 SL ticks | 3. Offsets & Thresholds | Integer (1–500) | 16 | Stop of bracket B3, in ticks. B3 is suggested when the ATR fits within it. |
| B3 contracts | 3. Offsets & Thresholds | Integer (0–100) | 1 | Contracts traded with B3. 0 skips this bracket. |
| B4 PT ticks | 3. Offsets & Thresholds | Integer (1–500) | 10 | Profit target of bracket B4, in ticks. Stored with the bracket; not used in the box calculations. |
| B4 SL ticks | 3. Offsets & Thresholds | Integer (1–500) | 20 | Stop of bracket B4, in ticks. Above this ATR the box shows NB (no bracket). |
| B4 contracts | 3. Offsets & Thresholds | Integer (0–100) | 1 | Contracts traded with B4. 0 skips this bracket. |

---

## 📝 Changelog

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