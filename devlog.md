# CrossCrease launcher devlog

## 2026-12-17 - Website standings by mode

The launcher previously fetched each player's aggregate record when a server had no rating ladder. A server with versusRecords already supplies a ranked, mode-specific board. Prefer those rows and preserve their rank for ties. Keep native ladders and the older fallback available.

Compared the compiled launcher against the public stats API. All four blocks matched (versusRecords, chel, otp and totals). Verified 52 finals, 13 players and 222 goals. Exercised all mode filters, row links in rank order, both goal sorts, name order, narrow column paging and a player profile in the offscreen Windows controls. Checked a 125 percent layout, the empty production team boards, the saved four-client Drop-In board and a native ladder. No public release.

## 2026-12-17 - Games played and additional stats

The NHL 17 feed counts starts in gamesPlayed and completed reports in totals.gamesReported. Verified 72 starts and 52 finals. Online Versus player GP counts completed games. The 13 player records added up to 104 appearances. Checked all row links in GP order, the other stat cards, the expanded profile and mode switching using the compiled launcher at normal and 125 percent scale.
