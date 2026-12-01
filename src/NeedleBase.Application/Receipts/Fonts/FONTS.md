# Receipt PDF font

**Noto Sans** (Regular and Bold) is embedded in the payment receipt PDF so amounts print as "GH₵ 300.00" (the cedi sign, U+20B5, is not in the built-in PDF fonts).

- License: SIL Open Font License 1.1 (see `OFL.txt`). Noto Sans has no Reserved Font Name.
- Upstream: https://github.com/notofonts/latin-greek-cyrillic (Noto Sans 2.004, as shipped in Ubuntu `fonts-noto-core`).
- Files: `NotoSans-Regular-Receipt.ttf`, `NotoSans-Bold-Receipt.ttf` — subsets made with fontTools `pyftsubset` (no hinting, no layout tables, all name records kept) covering Basic Latin, Latin-1, Latin Extended-A, Ɔ Ɛ ɔ ɛ, general punctuation, € ₵ № ™ −. About 24 KB each.
- Use: embedded resources of `NeedleBase.Application`, read by `ReceiptPdf` (phone PDF share and the customer receipt email attachment). Characters outside the subset print as "?".
- Rebuild: `pyftsubset NotoSans-Regular.ttf --unicodes="U+0020-007E,U+00A0-00FF,U+0100-017F,U+0186,U+0190,U+0254,U+025B,U+2010-2027,U+2030,U+20AC,U+20B5,U+2116,U+2122,U+2212" --no-hinting --layout-features='' --name-IDs='*' --name-legacy --name-languages='*' --notdef-outline --drop-tables+=GSUB,GPOS,GDEF,DSIG --output-file=NotoSans-Regular-Receipt.ttf` (same for Bold).
