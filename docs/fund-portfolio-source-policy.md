# Fund portfolio source policy

Fund portfolio acquisition is provider-neutral. A source adapter must provide stable object
identifiers, bounded discovery, and a controlled download reference before it can be enabled.

No Codal URL, vendor endpoint, SEO page, or scraping behavior may be implemented from assumption.
An adapter requires verified source details, credentials/configuration policy, and sanitized fixtures.
Until then, manual upload and an explicitly configured local/object-storage prefix are the only
supported acquisition paths; scheduled discovery must remain unavailable when no verified adapter
is configured.

## Codal adapter (change 179 «codal-fetch», 2026-12-04)

The Codal endpoints were verified on 2026-12-04 and are recorded in
`specs/179-fund-portfolio-answers/changes/codal-fetch/design-proposal.md`: the JSON letter search
(`search.codal.ir/api/search/v2/q`), the attachments page (`www.codal.ir/Reports/Attachment.aspx`) and the download
(`www.codal.ir/Reports/DownloadFile.aspx`). They need no credentials. The adapter is `CodalFundDisclosureClient`
(configuration section `CodalFundPortfolio`, off by default). It feeds the Feature 179 monthly import (preview, then
confirm for an explicit fund), not the older scheduled-discovery source registry. Its runs are manual («دریافت از کدال»);
a schedule is a separate change.
