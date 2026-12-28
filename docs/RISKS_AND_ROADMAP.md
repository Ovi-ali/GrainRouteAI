# Technical risks, assumptions, open questions and roadmap

## Assumptions made (please confirm)

| # | Assumption | Effect if wrong |
|---|---|---|
| A1 | Grain barge trips are **downbound** (toward the Gulf); river miles increase upstream | Lock-passing logic (`RouteImpact.PassesLock`) needs a direction flag for upbound moves |
| A2 | Route distance = sum of full segment lengths (approximate river miles) | Costs and transit times are approximate until terminal-to-terminal river miles are used |
| A3 | Delay penalty is linear: $ per ton per whole day late, one value per organization | Real contracts may have tiers, demurrage clocks, or per-customer terms |
| A4 | Low-water cost effect = cost per ton ÷ (1 − load reduction) | Real impact depends on draft, tow size limits and barge supply |
| A5 | Truck road distance = straight-line distance × circuity factor (1.25) | Use a routing service for real road miles |
| A6 | "Delay departure" assumes the carrier accepts the new date (always marked *not confirmed*) | — |
| A7 | Approval updates the plan in GrainRoute only; carrier booking stays manual | Booking integration is a later phase |
| A8 | Demo thresholds (gauge low/critical/flood) are illustrative | Must be replaced with values agreed with operations, USACE/NWS guidance |
| A9 | Waterways are shared reference data; terminals, rates, capacity belong to each organization | — |

## Missing requirements / open questions

1. **Contract terms:** hard vs flexible deadlines per customer, penalty schedules, partial-delivery rules.
2. **Rates:** source of contracted barge, rail and truck rates (manual entry, file import, or carrier API?).
3. **Capacity:** how carriers send capacity (email, portal, EDI). Today, offers are entered by users.
4. **Barge supply:** should alternate-terminal options also need recorded barge capacity at that terminal? (Today
   they assume the booked tow loads at the new terminal.)
5. **Upbound moves and other rivers** (Ohio, Arkansas, Tennessee-Tombigbee): scope and timing.
6. **Multi-leg shipments:** a shipment today has one mode and one route. Real moves can have legs.
7. **Notifications:** email/SMS provider and who gets which alert.
8. **Data access:** USACE LPMS has no public API (see DATA_SOURCES.md). Is a data agreement possible?
9. **Super Admin:** should it work across organizations (support tooling)? Today it is limited to its own organization for safety.

## Technical risks

| Risk | Level | Mitigation |
|---|---|---|
| Backend not yet compiled (no NuGet in build workspace) | Medium | Logic verified with a harness; first build checklist; CI builds on every push |
| No migrations yet | Low | Schema created from model on first start; generate `InitialCreate` (DEVELOPMENT_GUIDE) |
| Rules-based risk may mis-rank shipments | Medium | Confidence shown as Low; actual vs predicted report; replace with validated model (ML.NET) later |
| External sources change format, go offline or have unclear terms | Medium | Adapter per source, retries, "last successful update", unknown ≠ normal |
| OR-Tools native library in containers | Low | Uses the official NuGet runtime packages (linux-x64 included); test the Docker image in CI |
| Optimizer scale (many shipments at once) | Low now | One small MIP per shipment (milliseconds). Batch runs can move to SQS workers |
| Tenant data leaks through new queries | High impact | Global query filters + isolation test; code review rule for `IgnoreQueryFilters()` |
| JWT in browser localStorage | Medium | Short expiry, HTTPS, CSP. Consider HttpOnly cookie + refresh tokens before production |

## Roadmap

| Phase | Module | State |
|---|---|---|
| 1 | Foundation, authentication, roles, multi-tenancy | Done (MVP) |
| 2 | Logistics dashboard | Done (MVP) |
| 3 | Transportation network management | Done: waterways view, terminals CRUD, rail corridors, capacity view. Waterway editing UI for Super Admin: next |
| 4 | Shipment management | Done (MVP) |
| 5 | Barge disruption monitoring | Done with simulated provider; **next: NOAA NWPS and USACE CWMS adapters** |
| 6 | Shipment risk prediction | rules-v1 done; ML after validated history exists |
| 7 | Recovery recommendation engine | Done (OR-Tools, partial splits, approvals) |
| 8 | Rail disruption monitoring | Not started: STB EP 724 adapter, rail rules, customer railcar data |
| 9 | Multimodal optimization | Partly: truck + barge via alternate terminal. Next: barge + rail transloads, multi-leg shipments |
| 10 | Advanced AI and analytics | Not started |

Suggested next steps in order: (1) first compile + `InitialCreate` migration + CI green; (2) NOAA NWPS adapter for
Mississippi gauges; (3) capacity and rate import (CSV); (4) email notifications; (5) rail module.
