# Lefteria UI direction

The December 2026 direction applies to the public website, desktop app,
installed phone app, and role-based admin. Lefteria uses its own crest, approved
black, gold and white palette, Fira Sans and Fira Sans Extra Condensed, and club
photography. References inform information hierarchy and interactions. Each
screen follows the purpose and the data of its Lefteria route.

| Reference | Pattern applied to Lefteria |
|---|---|
| [Juventus](https://www.juventus.com/en/teams/first-team-men/) | Strong typography and a single First Team area for matches, roster and standings |
| [Real Madrid](https://www.realmadrid.com/en-US/football/first-team) | Clear route hierarchy and separate sporting and service destinations |
| [Paris Saint-Germain](https://www.psg.fr/en/shop) | Product photography and short commercial labels |
| [Manchester City](https://live.mancity.com/news/club/how-to-follow-man-city-on-our-digital-estate-2025-26-63889210) | Match status and score first, with published match content grouped underneath |
| [AC Milan](https://www.acmilan.com/en/news/photogallery/latest) | Large editorial photography, strong contrast, and a distinct visual rhythm |
| [Inter Miami](https://www.intermiamicf.com/) | Campaigns with their own image, destination, and action |
| [FC Barcelona](https://barcaacademy.fcbarcelona.com/en/about-us/success-methodology) | Clear Academy programmes and separate registration and methodology paths |
| [Arsenal](https://www.arsenal.com/news/all/4) | A focused newsroom with publication filters and clear featured-story hierarchy |
| [Bayern Munich](https://fcbayern.com/en/teams/first-team) | Player portraits, positions, and published statistics organised for quick scanning |
| [Liverpool](https://www.liverpoolfc.com/) | Editorial prominence for club stories, community and matchday context |

Use the desktop side rail for the website, desktop app, and admin. The installed
phone app uses bottom navigation. The public homepage presents the next published
game beside the hero photograph on desktop, with the Academy, First Team,
Matches, and Shop links immediately beneath. The Matches shortcut leads into
First Team. News, events, legal documents, shop listings and service forms each
have their own composition. Use motion to communicate a meaningful state change
and respect the reduced-motion preference.

The admin prioritises compact actions, tables and forms scoped to the signed-in
role. The Visual Page Builder controls the published page content and design
settings. Public and member views render verified projections, including real
unavailable and empty states. Use published categories and sizes for shop
filtering and keep order and payment availability explicit.

The browser's extra preview Basic-auth gate is removed separately. This does
not remove application admin/mobile login, role/organization checks, durable
throttling or mutation guards. Unfinished destinations should return ordinary
application responses instead of repeatedly asking for server credentials.

## Workflow completion

The original GitHub baseline remains380b402. Individual player/detail/statistics
and Academy registration are requested functional work, not styling completion.
Public player projections must preserve source filters and intentional fields,
abbreviate Academy surnames before serialization and exclude private contacts,
DOB, guardian, medical, contracts and account data. Statistics must come from the
recorded source; empty or unavailable data cannot become invented zeroes.

The original Academy registration is an anonymous five-step persisted workflow,
distinct from the customer email/password and mobile OTP identity realms. Its
guardian, emergency, medical, consent and signature fields require a real private
store, validation, abuse controls and a permission-scoped administration workflow.
Do not ship a decorative registration form or claim success without persistence.
