# External data sources and integration strategy

Rule: **never fabricate real-time information.** Today only a *simulated* provider exists. Real adapters are built
one at a time, after their official documentation, access rules and data formats have been checked. The facts below
were checked on 2026-12-15. Check them again before you build each adapter.

## How a provider plugs in

1. Implement `IWaterwayDataProvider` (or a new interface for locks, rail or weather) in
   `GrainRoute.Infrastructure/DataProviders`. Return readings with the **provider's own timestamp** and a source reference.
2. Register it in `Infrastructure/DependencyInjection.cs` behind a config switch.
3. `DataIngestionBackgroundService` polls on a schedule. It retries 3 times with back-off, logs every attempt,
   writes `DataSourceUpdates` (last attempt, **last successful update**, record count, error) and catches all errors,
   so a failing source never crashes the API.
4. Readings go through `DisruptionDetectionService` with `isSimulated: false` and `organizationId: null` (public data).
5. The UI shows the source, the source time and the last successful update for every disruption and provider.

## Sources

### 1. USACE Corps Water Management System Data API (CWMS / CDA): water levels at Corps projects

- What: the Corps' public REST service for water management data: time series (stage, flow, pool elevation, precipitation), locations, ratings and location levels.
- Base URL / docs: `https://cwms-data.usace.army.mil/cwms-data/` (Swagger UI at `/swagger-ui.html`), docs at cwms-data-api.readthedocs.io, source on GitHub `USACE/cwms-data-api`.
- Access: public data is accessible without authentication; write operations require an API key.
- Use in GrainRoute: pool/tailwater stage at Illinois and Upper Mississippi lock projects. Map each `WaterwaySegment.ReferenceGauge` to a CWMS time-series id per district office (e.g. MVR Rock Island, MVS St. Louis).
- To verify first: exact time-series ids for each gauge, update frequency, rate limits.

### 2. NOAA National Water Prediction Service (NWPS) API: river gauges, forecasts, flood and low-water levels

- What: the API serves official NWS streamflow forecasts, stream observations, National Water Model streamflow output, crest history, flood impacts, low water history, flood category levels, and location metadata.
- Example request: https://api.water.noaa.gov/nwps/v1/gauges/LOLT2/stageflow. Docs at `https://api.water.noaa.gov/nwps/v1/docs/`.
- Notes: this service does not contain historical data other than crest and low water history, so GrainRoute must store its own history (`WaterLevelObservations`) for later model training. When a gauge is set to Out Of Service, the gauge's data will no longer be available in the API, so the adapter must treat a missing gauge as "no data", never as "normal".
- Use: St. Louis, Memphis and other Mississippi gauges (observed stage + forecast), plus flood categories to fill the threshold fields.

### 3. USACE Lock Performance Monitoring System (LPMS) / Corps Locks: lock status, queues, closures

- What: daily and half hourly snapshots of data on U.S. flag vessels and foreign vessels transiting a USACE owned or operated lock structure, with outputs such as lock queue reports, lock queue flotilla reports, lock status reports, monthly locked tonnage reports.
- Limitation: only accessible on USACE ACE-IT Machines; non-USACE must submit FOIAs to get non-publicly available LOMA data. The public Corps Locks website gives a snapshot. **There is no documented public API**, so do not scrape it without written permission. Options: (a) navigation notices published by USACE districts, (b) the LPMS-derived datasets on USDA AgTransport (below), (c) a data agreement with USACE.
- Static lock characteristics: the USDOT/BTS NTAD "Waterway Locks" dataset (ArcGIS Feature Service) can replace the approximate lock positions in the seed data.

### 4. USDA AgTransport (Agricultural Transportation Open Data Platform): barge rates and movements

- What: a free, open-data platform with dashboards and interactive reports derived from our rail, barge, truck, and ocean transportation datasets, and it automatically generates and maintains an Application Programming Interface (API) for each dataset.
- Example endpoint pattern (Socrata-style): `https://agtransport.usda.gov/api/v3/views/<dataset-id>/query.json`. For example, downbound barge grain movements are dataset `n4pw-9ygw`, derived from the Army Corps of Engineers' Lock Performance Monitoring System.
- Use: weekly barge spot rates (to compare against customer rates, never to replace contracted rates silently), lock movements for historical delay patterns (training data for a future ML model), grain movements by mode.
- Note: USDA is providing this open data visualization platform from a 3rd party vendor. The vendor may have different terms of service than USDA. Check the terms before automated use.

### 5. Surface Transportation Board (STB): rail service performance (Phase 8)

- What: The Surface Transportation Board requires Class I rail carriers to provide weekly reports containing data on rail service performance. EP 724 rail service data is now available through the agency's Open Data Portal.
- Use: corridor-level railroad performance (dwell, velocity, cars online, grain car orders) for the rail disruption module.
- Important: this is **public, system-level performance data, not shipment tracking**. The UI and data model must keep "railroad performance" separate from "where is my railcar". Shipment-level rail tracking comes from customer data or carrier EDI/APIs.

### 6. NOAA weather (later)

- National Weather Service API (`api.weather.gov`) for alerts along river corridors (fog, ice, high wind). This feeds `WeatherObservations` and a future `WeatherRisk` rule.

### 7. Customer-provided data

- Shipments, railcar and barge assignments, contracted rates, carrier capacity offers. Phase 1 supports manual entry and the REST API. Later: CSV import and EDI (e.g. 214/322 status messages) per customer.

## Data quality rules (all providers)

- Store `Source`, `SourceTimestamp`, `SourceReference` (original identifier or payload) and `IsSimulated` on every record.
- Treat missing or old data as **unknown**, never as normal. Show "last successful update" in the UI.
- Convert units at the adapter edge (feet, UTC).
- Keep raw readings (observations tables) so rules can be replayed and models trained later.
