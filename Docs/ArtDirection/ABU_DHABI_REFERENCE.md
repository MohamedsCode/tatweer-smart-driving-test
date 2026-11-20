# Abu Dhabi Residential & Street Reference (Art Direction)

Scope: Khalifa City (A), Al Mushrif, Mohammed Bin Zayed City (MBZ), Al Bateen, Al Raha / Al Reem low-rise, Mussafah/MBZ shabiya parades. State as of Nov 2026.
Target: stylized but believable Quest 2 city (about 1–4k triangles per building at near LOD).
Policy: links only. No photos are copied into the project. Every recommended building is an **original archetype**.

**Confidence tags used throughout**

| Tag | Meaning |
|---|---|
| **[S]** | Stated in the cited source (regulation, official release, or named project page). |
| **[S2]** | Secondary source (news, listing or third-party paper). Plausible, but not the regulation text. |
| **[O]** | Commonly observed in these districts but not found in a citable document. Check it on Google Street View (UAE coverage) or the linked listing photos before treating it as fact. |
| **[A]** | Modelling assumption chosen for the game, consistent with [S]/[O]. |

**Sources that could not be read in full:** the Abu Dhabi Urban Street Design Manual (USDM, UPC 2010) PDF mirrors blocked automated download. USDM values below therefore come from secondary papers and news reports quoting it.

---

## 1. Visual identity summary

1. **Light, matte, earth-toned palette.** Masonry is rendered white to sand to muted earth colours. Abu Dhabi's mosque regulations write this rule down: façade colours must be "derived from the existing natural landscape, ranging from white to muted earth tones", and bright, glossy or reflective colours are prohibited **[S]** ([ADMDR Vol.2 §4.7.2](https://www.dmt.gov.ae/-/media/Project/DMT/DMT/E-Library/0001-Manuals/MDR/D/EN/volume-2-Design---En.pdf)). Most private villas and low-rise blocks follow the same range **[O]**.
2. **Named government reference colours** (published with RGB values) **[S]**:
   - Sand Dune `#F7EDD3`
   - Coral White `#F9EEDE`
   - Sandstone `#D1C9B5`
   - Glittering Sand `#979381`
   - Desert Sun `#DF8B1A`
   - Accents: Heritage Red `#892004` and Oasis `#817F54`

   These anchor the whole palette (same source).
3. **Flat roofs with a defined parapet.** Pitched roofs are rare outside "Mediterranean" themed compounds **[O]**. The mosque regulations require a flat roof with a defined parapet **[S]**.
4. **Massing is blocky and solid, with recessed openings.** The wall-to-window ratio is low on public façades. Mosques cap openings at 16% of the façade **[S]**, and villas are typically around 15–25% **[O]**.
5. **Privacy is a primary design driver.** Plots are walled, gates are solid, windows facing the street are screened, and there is a separate majlis (guest hall). These elements come up in the villa rules **[S]** ([DMT Al Falah rules](https://dmt.gov.ae/en/adm/Media-Centre/News/26Mar2025)).
6. **Plot grid.** Emirati villa plots are about **30 × 36 m** (≈1,080 m²) **[S2]** ([The National](https://www.thenationalnews.com/uae/emiratis-to-be-given-3000-housing-plots-1.443387)). Plots are walled on all sides and front 1+1 or 2+2 local streets.
7. **Three villa "styles" coexist on the same streets:**
   - Arabic/traditional (arches, barjeel/wind-tower references, crenellations, dark timber lattice)
   - Contemporary (cubic volumes, louvres, stone)
   - "Mediterranean"

   Developers explicitly market this split, for example Al Reef's Arabian / Desert / Mediterranean / Contemporary clusters **[S2]** ([Bayut](https://www.bayut.com/area-guides/al-reef-villas)).
8. **Materials (low-rise):**
   - Textured cement render, often a fine sand-float finish
   - Beige limestone/sandstone cladding on the ground floor and frames
   - Dark-bronze or champagne aluminium window frames
   - Green, blue or grey tinted glazing
   - Dark brown timber (or timber-look) gates and lattice

   **[O]**, with the Yas Emirati housing article confirming "sand-textured exterior with dark brown woodwork" **[S2]**.
9. **Roofs carry visible mechanical clutter:** AC condensers, water tanks and stair bulkheads. On low-rise and older villas these are usually screened by the parapet or by louvred enclosures. Newer rules require rooftop MEP to be screened and set back (3 m on mosques **[S]**, 2 m from parapet on Al Falah villas **[S]**).
10. **Street edge.** Kerbs are colour-coded:
    - Turquoise + white = premium paid parking
    - Turquoise + black = standard paid parking
    - Yellow or grey = no parking

    **[S]** ([ADDC/Mawaqif](https://www.addc.ae/en-US/residential/Pages/Understanding-Mawaqif.aspx)). Unpainted grey precast kerbs are the default elsewhere **[O]**.
11. **Street design.** Streets are wide. Lanes are 3.0–3.3 m on urban streets, and 3.5 m outer lanes on avenues and boulevards **[S2]**. Medians are planted, mostly with date palms and increasingly with ghaf and neem **[S]**.
12. **Lighting.** Poles are tall and evenly spaced. Residential streets have 8–10 m poles about every 40–45 m on one side; avenues and boulevards have 14 m twin-arm median poles about every 55–69 m **[S2]**. LED light is around 3000 K warm white **[S2]**.
13. **Signage.** Shopfront signs are Arabic-first, with English permitted "as a second language (in Latin letters)". Signs sit in a strictly aligned fascia band no taller than 1 m **[S]** ([DMT Commercial Signage Regulations v5, 2022](https://www.dmt.gov.ae/-/media/Project/DMT/DMT/E-Library/10-22/Commercial-Signage-Regulations---Version-5.pdf)).
14. **Ground plane.** Dust and sand dominate. Façades have dust gradients at the base, verges are sand or gravel, and turf appears only in irrigated medians and parks **[O]**. For the game, use a vertex-colour dust gradient on the bottom 0.5–1.0 m of every building **[A]**.
15. **Scale and density.** Districts are low and horizontal, mostly G+1 villas and G+3/G+4 blocks. Skyline accents are minarets and the occasional G+6–G+8 mixed-use block **[O]**. Khalifa City is described as "one of Abu Dhabi's lowest-density urban environments" **[S2]** ([LuxHabitat](https://www.luxhabitat.ae/areas/abu-dhabi/khalifa-city/)).

---

## 2. Categories

### 2a. Large Emirati villas (Khalifa City / MBZ, G+1)

| Item | Detail |
|---|---|
| **References** | Khalifa City A standalone villas and compounds ([Bayut area guide](https://www.bayut.com/area-guides/khalifa-city-a/); [Gulf News area watch](https://gulfnews.com/business/property/area-watch-khalifa-city-a-in-abu-dhabi-1.790418); listing photos e.g. [Property Finder KCA villas](https://www.propertyfinder.ae/en/area-insights/abu-dhabi/khalifa-city-khalifa-city-a-khalifa-city-a-villas)). MBZ villas (same typology). Al Falah Emirati community, Aldar, about 6,000 villas, built ([RLB](https://www.rlb.com/middle-east/projects/al-falah-community-development/)). |
| **Period** | 1990s–2020s. Most KCA/MBZ stock dates from 2000–2015. |
| **Characteristics** | <ul><li>Detached G+1 on a walled plot. A roof terrace is common, and a rooftop majlis has been allowed since 2025 **[S]**.</li><li>Symmetric or near-symmetric main façade with a central double-height entrance portal (arched or rectangular frame), often with columns.</li><li>Separate majlis block near the gate, with a max height of 6 m in Al Falah rules **[S]**.</li><li>Car shade (tensile fabric or metal) inside the wall **[S]**: car shades "must align architecturally with the villa in materials and colours". At least 2 parking spaces per plot **[S]**.</li></ul> |
| **Materials** | <ul><li>Cement render (sand-float texture)</li><li>GRC (glass-reinforced concrete) mouldings and arches</li><li>Beige stone cladding at the base and around openings</li><li>Bronze aluminium windows; tinted glass</li><li>Wooden or steel-faced gates</li><li>PVC-coated tensile car-shade fabric **[O]**</li></ul> |
| **Colours** | <ul><li>Walls: Sand Dune `#F7EDD3` / warm beige `#E3D3B5`</li><li>Stone trims: `#D1C9B5`</li><li>Cornice/band accents: `#A8865F`</li><li>Window frames: `#4A3B2E`</li><li>Glazing: `#5E7A80` (tinted)</li><li>Gate timber: `#4E3626`</li><li>Car-shade fabric: off-white `#EDEBE4` or sand `#CBB894`</li></ul> |
| **Distinctive elements** | <ul><li>Compound wall with stone-capped piers every 3–4 m.</li><li>Pedestrian gate plus a double vehicle gate (solid, often with a geometric lattice panel at the top).</li><li>Mashrabiya-pattern screens on stair windows and the majlis.</li><li>Projecting cornice band at each floor line.</li><li>Parapet with simple stepped or crenellated cap.</li><li>Rooftop AC units and water tanks.</li></ul> |
| **Dimensions** | <ul><li>Plot 30 × 36 m **[S2]**. Built area for the Al Samha villas was reported at about 505 m² on 1,080 m² **[S2]**.</li><li>Front setback 1.5 m under the 2025 amendment **[S]** ([Media Office](https://www.mediaoffice.abudhabi/en/infrastructure/strengthening-family-and-community-bonds-department-of-municipalities-and-transport-introduces-amendments-to-private-villa-building-regulations/)). Older stock typically sits 3–6 m behind the wall **[O]**.</li><li>Ground floor raised about 0.45 m above road level **[S2]**.</li><li>Floor-to-floor 4.0–4.5 m **[A]** (Emirati villas have tall ceilings).</li><li>Parapet 1.2–1.5 m **[A]**. Total height to parapet about 10–11 m **[A]**.</li><li>Compound wall 2.5–3.0 m **[O]**; no official figure found. Existing walls may not be modified **[S]**. Lightweight privacy screens are allowed up to 6 m above mid-road level, set back 2 m from the front boundary **[S]**.</li><li>Windows: vertical, about 1.2–1.5 m W × 2.0–2.4 m H, recessed 0.2–0.3 m, sill around 0.9 m **[A]**.</li><li>Entrance portal: about 3–4 m W × 6–7 m H (double height) **[A]**.</li><li>Vehicle gate: 5–6 m W × 2.6–3.0 m H **[A]**.</li><li>Car shade: about 6 × 6 m, 2.6–3.0 m clear **[A]**.</li></ul> |
| **Game-ready implementation** | <ul><li>**Geometry:** main box masses, parapet lip (single extrusion), portal frame and columns (6–8 sides), window recesses (one inset ring per window, or one inset per window *band*), compound wall with pier boxes and gate planes, car-shade frame plus a sagging quad.</li><li>**Texture/normal:** render grain, stone joints, mashrabiya (opaque baked pattern with dark "holes" rather than alpha clip, to avoid overdraw on Quest), mouldings smaller than 10 cm, AC grilles.</li><li>**Budget:** villa about 1.8–2.8k tris, wall and gates about 300–500.</li><li>**Material:** one 2048 trim sheet shared by all villas, with a 2–3 colour-variant palette swap via vertex colour or material property block.</li></ul> |

### 2b. Contemporary minimalist villas

| Item | Detail |
|---|---|
| **References** | Al Reef "Contemporary" cluster (built 2008–2012) ([Bayut](https://www.bayut.com/area-guides/contemporary-style-al-reef-villas/)). Saadiyat Beach Villas, contemporary type, TDIC, 344 villas, built. Online reviews describe flat roofs and geometric windows mixed with Arabian elements **[S2]** (photo feature: [The National](https://www.thenationalnews.com/lifestyle/home/an-exclusive-look-inside-saadiyat-beach-villas-1.427518)). Newer private rebuilds in Khalifa City / Al Bateen **[O]**. |
| **Period** | 2010–2026. This type is increasingly common in private rebuilds. |
| **Characteristics** | <ul><li>Interlocking rectilinear volumes with 1–3 m cantilevers.</li><li>Large floor-to-ceiling glazing behind vertical or horizontal louvre screens.</li><li>Flush or very thin parapets, with the roof edge read as a crisp band.</li><li>Stone-clad "feature" wall plane.</li><li>Compound wall in matching stone, sometimes with a slatted aluminium gate.</li></ul> |
| **Materials** | <ul><li>Large-format limestone or porcelain cladding</li><li>White or light-grey render</li><li>Powder-coated aluminium louvres (timber-look or charcoal)</li><li>Clear or low-iron double glazing</li><li>Black or charcoal frames</li></ul> |
| **Colours** | <ul><li>Render: `#F2EFE8`</li><li>Stone: `#D8C7A6`</li><li>Louvres: timber-look `#8A6440` or charcoal `#4B4B4B`</li><li>Frames: `#2E2E2E`</li><li>Glass: `#6F8A90` with a sky reflection</li></ul> |
| **Distinctive elements** | <ul><li>Horizontal louvre band wrapping a first-floor box.</li><li>Recessed entrance under a cantilever.</li><li>Slot windows.</li><li>Pergola over the roof terrace.</li><li>Linear LED strip under cantilevers (night).</li></ul> |
| **Dimensions** **[A]** | <ul><li>Footprint 18–22 × 12–16 m.</li><li>Floor-to-floor 3.6–4.2 m.</li><li>Parapet or edge band 0.3–0.6 m above roof.</li><li>Glazing panels 2.4–3.0 m W × 3.0–3.5 m H.</li><li>Louvre blades 50–100 mm deep at 100–150 mm pitch.</li><li>Cantilever 1.5–3 m.</li><li>Wall 2.4–3.0 m.</li></ul> |
| **Game-ready implementation** | <ul><li>**Geometry:** boxes, cantilever slab, recessed glazing plane (one quad per panel band), louvre *frame* only.</li><li>**Texture:** louvre blades as a normal-mapped and baked-AO texture on one quad. Model blades as geometry only in a hero version, at about 2 tris per blade and fewer than 40 blades.</li><li>**Glass:** opaque shader with a cubemap/reflection-probe tint. No transparency.</li><li>**Budget:** about 1.5–2.5k tris.</li></ul> |

### 2c. Traditional-influenced / Arabic-inspired villas

| Item | Detail |
|---|---|
| **References** | Yas Island Emirati housing (UPC; first 488 villas handed over Aug 2018): "sand-textured exterior with dark brown woodwork", wooden lattice doors, barjeels (wind towers), two courtyards **[S2]** ([Gulf News](https://gulfnews.com/lifestyle/home/a-new-twist-on-arabic-architecture-1.864502)). Al Reef "Arabian" and "Desert" clusters, with domes, arches, courtyards and earthy stucco **[S2]** ([Bayut desert style](https://www.bayut.com/area-guides/desert-style-al-reef-villas)). Many KCA/MBZ private villas **[O]**. Vernacular vocabulary (recessed openings, mashrabiya, stout forms) is documented in [ADMDR Vol.2 and its Vernacular Study appendix](https://mosqpedia.org/asfaar/abu-dhabi-mosque-development-regulations-volume2-design/) **[S]**. |
| **Period** | 2000s–2020s (revivalist). |
| **Characteristics** | <ul><li>Arcaded loggia (riwaq-like) on the ground floor.</li><li>Pointed, four-centred or round arches.</li><li>Crenellated or stepped parapets (triangular or stepped merlons).</li><li>Square wind-tower (barjeel) volumes rising 2–4 m above the roof, with vertical slot openings.</li><li>Deeply recessed small windows with timber or GRC screens.</li><li>Heavy timber main door.</li></ul> |
| **Materials** | <ul><li>Rough or sand-textured render (imitating coral-stone/gypsum plaster)</li><li>GRC arches and merlons</li><li>Dark timber or timber-look doors and screens</li><li>Occasional exposed "coral stone" panels</li></ul> |
| **Colours** | <ul><li>Walls: `#E6D2AC` (sand) or `#D9C29A` (darker earth)</li><li>Trims: `#F9EEDE` (Coral White)</li><li>Timber: `#4E3626`</li><li>Accents: Heritage Red `#892004` (doors/trims, sparingly) and Oasis `#817F54` **[S]**</li></ul> |
| **Distinctive elements** | <ul><li>Barjeel with 4 sides × 2–3 vertical slots.</li><li>Crenellations at a 0.4–0.6 m module.</li><li>Arcade of 3–5 arches.</li><li>Rain spouts (marzam) projecting 0.3–0.5 m.</li><li>Studded timber door in a deep frame.</li></ul> |
| **Dimensions** **[A]** | <ul><li>Footprint 20–24 × 14–18 m.</li><li>Floor-to-floor 4.0–4.5 m.</li><li>Parapet 1.2–1.5 m plus merlons 0.4–0.6 m.</li><li>Barjeel 2.5–3.5 m square in plan, 3–4 m above roof.</li><li>Arch bays 3.0–3.6 m c/c, 4–5 m to the crown.</li><li>Windows 0.9–1.2 m W × 1.6–2.0 m H, recess 0.3–0.4 m.</li></ul> |
| **Game-ready implementation** | <ul><li>**Geometry:** arches as a single extruded arcade strip (about 12–16 segments per arch, front faces only), barjeel boxes with recessed slot faces, merlons as one row of extruded teeth (merge into the parapet mesh).</li><li>**Texture:** lattice, door studs, plaster roughness.</li><li>**Budget:** about 2.5–3.5k tris. Arches are the main cost; drop to a flat lintel at LOD1.</li></ul> |

### 2d. Low-rise apartment buildings (G+3 / G+4, MBZ, Mushrif, Mussafah shabiya)

| Item | Detail |
|---|---|
| **References** | MBZ City and Mussafah "Shabiya" plots. Listings show G+3 / G+4 buildings with ground-floor shops and about 4 flats per floor, e.g. ["5 floors, 20 apartments, shops and offices"](https://www.bayut.com/property/details-5109824.html) **[S2]**. Al Mushrif and other older island neighbourhoods have similar walk-up blocks **[O]**. |
| **Period** | 1990s–2020s. Most MBZ stock dates from 2008–2020. |
| **Characteristics** | <ul><li>Rectangular slab on a full or near-full plot, often on a corner.</li><li>Ground floor: shops (on the commercial frontage) or open pilotis parking (on residential plots).</li><li>Upper floors have repetitive window bays with small balconies or none (privacy). Bays are flanked by vertical "column" bands or framed by a projecting grid.</li><li>Corner volume emphasised with a raised parapet, arch motif or a glazing strip.</li><li>Roof: stair/lift bulkhead (about 3 m), water tanks, rows of split-AC condensers; window-AC sleeves on older blocks.</li></ul> |
| **Materials** | <ul><li>Painted render over block</li><li>GRC frames and cornices</li><li>Aluminium windows; reflective tinted glass (blue/green/grey) on older blocks</li><li>Granite or ceramic cladding on the ground-floor columns</li><li>Aluminium composite panel (ACP) fascia on shopfronts</li></ul> |
| **Colours** | <ul><li>Body: `#E3D3B5` / `#EADFC8` / light grey `#CFCBC4`</li><li>Frames and bands: `#A8865F` or white `#F2EFE8`</li><li>Glass: `#4F7A86` (green-blue reflective)</li><li>Ground-floor cladding: `#8C8478`</li></ul> |
| **Distinctive elements** | <ul><li>Stacked balconies 1.2–1.5 m deep with solid or perforated-metal parapets.</li><li>Shading fins.</li><li>Residential entrance with glass door and canopy, set between shops.</li><li>Building number plate and name in Arabic and English.</li><li>Split-AC units on balconies.</li></ul> |
| **Dimensions** | <ul><li>Plot frontage 20–30 m **[A]**; footprint about 22–26 × 16–20 m **[A]**.</li><li>Ground floor 4.5–5.5 m (with a mezzanine for shops) **[A]**. The signage rules define a fascia plus mezzanine zone **[S]**.</li><li>Typical floors 3.2–3.4 m **[A]**; parapet 1.2 m **[A]**.</li><li>G+4 total ≈ 19–20 m plus bulkhead **[A]**.</li><li>Windows 1.2–1.8 m W × 1.5 m H (living) and 0.6 × 0.6 m (bath) **[A]**.</li><li>Balcony 1.2–1.5 m deep × 3–4 m wide **[A]**.</li></ul> |
| **Game-ready implementation** | <ul><li>**Geometry:** box, 1 bay-module mesh repeated (frame grid as extruded bands at 0.1–0.2 m), balcony slabs as boxes, roof bulkhead plus 3–6 AC boxes, ground-floor columns.</li><li>**Texture:** window glass and frames, AC sleeves, curtains. Use a 2–3 variant "lit window" atlas for night.</li><li>**Budget:** about 2.5–4k tris.</li><li>**Modularity:** build as **kit pieces** (corner bay, mid bay, GF shop bay, GF parking bay, roof kit) so blocks can be assembled at 2–6 bays.</li></ul> |

### 2e. Neighbourhood commercial parades

| Item | Detail |
|---|---|
| **References** | MBZ / Mussafah shabiya ground-floor retail. Khalifa City A and MBZ corner shop clusters (groceries, cafeterias, laundries, pharmacies, salons) **[O]**. Neighbourhood centres with "a mosque, a market square, and local shops" at Al Falah **[S]** ([RLB](https://www.rlb.com/middle-east/projects/al-falah-community-development/)). The signage regulation formally recognises colonnaded shopfronts (internal colonnade, between-columns, external parapet), so colonnade parades are an established form **[S]**. |
| **Period** | 1990s–2026. |
| **Characteristics** | <ul><li>Continuous row of 4–8 m wide shop bays, mostly glass shopfronts with a fascia sign band above the door.</li><li>A mezzanine band above that on G+M or G+n buildings.</li><li>Shade provided by a deep colonnade/arcade (2.5–4 m), a cantilevered metal canopy, or fabric/louvre shades.</li><li>Nose-in parking directly in front, often on Mawaqif turquoise kerbs **[S]**.</li></ul> |
| **Signage rules** **[S]** ([DMT Commercial Signage Regulations v5.0, 2022](https://www.dmt.gov.ae/-/media/Project/DMT/DMT/E-Library/10-22/Commercial-Signage-Regulations---Version-5.pdf)) | <ul><li>**Language:** Arabic primary. A sign may include "a second language (in Latin letters)" and a logo. Phone numbers or websites may cover at most 10% of the sign area. No third-party product ads.</li><li>**Horizontal (fascia) sign:** height ≤ the signage zone, **1 m max**; width ≤ the storefront width. Min 5 cm edge, background ≤10 cm thick, total sign ≤25 cm thick.</li><li>**Fascia vs parapet:** the sign goes on the fascia if the fascia is ≥80 cm, otherwise on the parapet (the slab band between GF and the first floor). For glass storefronts without a fascia, the sign's minimum height above ground is **2.5 m**.</li><li>**Alignment:** all signs in a zone must be "consistent in height and position", i.e. one continuous aligned band.</li><li>**Projecting sign:** background ≤15 cm thick, ≤15 cm off the wall. Allowed at mezzanine level only for clinics, salons and health clubs.</li><li>**Mezzanine sign:** ≤2 m high (or ≤ the mezzanine height), ≥20 cm from the parapet sign.</li><li>**Between-column signs:** bottom ≥2.4 m above ground.</li><li>**Building-top sign:** ≤2 m high and ≤75% of the building width. Entrance plaques about 75×75 cm / 85×65 cm / 1 m×50 cm.</li><li>**Lighting:** no exposed bulbs, cables concealed. Only 3D letters without a background (and banners) may be externally lit, with fixtures ≤15 cm from the sign.</li><li>**Commercial use in a villa:** sign ≤3.75 m² on the villa body (e.g. 1 × 3.75 m), ≤1.5 m² on the boundary wall (e.g. 2 × 0.75 m).</li></ul> |
| **Materials** | <ul><li>ACP fascia</li><li>3D acrylic/metal letters, internally lit</li><li>Aluminium storefront framing</li><li>Granite or porcelain column cladding</li><li>Steel canopy with metal deck or tensile fabric</li><li>Concrete or interlocking pavers in front</li></ul> **[O]** |
| **Colours** | <ul><li>Building body follows 2d.</li><li>Fascia background usually white `#F2F2F2`, light grey `#D0D0D0` or brand colour.</li><li>Letters: brand colours (green grocery `#2E8B3E`, red `#C8102E`, blue `#1F5FA8`).</li><li>Canopy: white or charcoal.</li></ul> **[A]**. Keep saturated colour *only* in signage. |
| **Dimensions** **[A]** | <ul><li>Bay 6 m c/c (range 4–8).</li><li>Shopfront glazing 3.0–3.5 m H, door 2.4–2.7 m H.</li><li>Fascia 0.8–1.0 m.</li><li>GF floor-to-floor 4.5–5.5 m.</li><li>Colonnade depth 3 m, columns 0.5–0.6 m square.</li><li>Canopy projection 1.5–2.5 m at 3.0–3.5 m height.</li><li>Sidewalk in front 3–5 m, then the parking bay (5.5 m deep, 2.5 m wide).</li></ul> |
| **Game-ready implementation** | <ul><li>**Geometry:** bay module (columns, fascia band, canopy slab), glass as one recessed quad per bay.</li><li>**Texture:** sign atlas of 16–32 fictional bilingual shop signs (original names only, **no real brands**), each about 1 m × 4–6 m, emissive mask for night.</li><li>**Interiors:** one shared shop-interior parallax/cubemap card, or a dark gradient.</li><li>**Budget:** about 150–250 tris per bay.</li></ul> |

### 2f. Small office / mixed-use (G+4 to G+8)

| Item | Detail |
|---|---|
| **References** | Al Raha Beach / Al Bandar, Aldar, completed Sep 2010: 511 residential units, 21 retail units, "folded façades … create balconies" **[S]** ([Aldar facts](https://cdn.aldar.com/ar/Our-Portfolio/Residential/al-raha-beach/Al-Bandar/project-features); [Broadway Malyan](https://www.broadwaymalyan.com/projects/al-bandar/)). Khalifa City A and MBZ commercial frontages along main roads: G+4–G+8 blocks with showrooms, clinics and offices **[O]**. |
| **Period** | 2005–2026. |
| **Characteristics** | <ul><li>Two-part form: a 1–2 storey retail/showroom podium (double-height glazing) plus a residential or office shaft.</li><li>Gridded façade with a ribbon or punched window pattern.</li><li>Vertical fins or brise-soleil on east and west faces.</li><li>Building-top sign zone.</li><li>Clinics and salons use the mezzanine sign band **[S]**.</li></ul> |
| **Materials** | <ul><li>Curtain wall or ribbon glazing (tinted, low-reflectance)</li><li>ACP or GRC cladding panels</li><li>Stone-clad podium columns</li><li>Aluminium fins</li></ul> **[O]** |
| **Colours** | <ul><li>Cladding: `#D8CFC0` / `#BFB6A6`</li><li>Accent panels: `#8C8478` / `#5A5A5A`</li><li>Glass: `#5E7A80`</li><li>Fins: `#A8865F` or white</li></ul> |
| **Distinctive elements** | <ul><li>Building-top sign (≤2 m H, ≤75% width) **[S]**.</li><li>Recessed lobby with a canopy.</li><li>Rooftop plant screen.</li><li>Corner fins.</li></ul> |
| **Dimensions** **[A]** | <ul><li>Footprint 26–34 × 18–24 m.</li><li>Podium floor-to-floor 5–6 m.</li><li>Office floors 3.8–4.0 m; residential 3.2–3.4 m.</li><li>Ribbon windows 1.8–2.2 m H; fins 0.3–0.6 m deep at 1.2–1.5 m spacing.</li><li>Plant screen 2.5–3.5 m.</li></ul> |
| **Game-ready implementation** | <ul><li>**Geometry:** podium box, shaft box, 1-band floor slabs (thin protruding lines), fins only on corners or edges (3–8 fins).</li><li>**Texture:** window grid with a baked interior-light variation.</li><li>**Budget:** about 2.5–4k tris.</li></ul> |

### 2g. Neighbourhood mosques

| Item | Detail |
|---|---|
| **References** | [Abu Dhabi Mosque Development Regulations (ADMDR) Vol.2 – Design](https://www.dmt.gov.ae/-/media/Project/DMT/DMT/E-Library/0001-Manuals/MDR/D/EN/volume-2-Design---En.pdf) (DMT / Mosque Development Committee; planning volume approved Nov 2012) applies to **all new mosques** and to replacements of demolished ones **[S]**. Existing neighbourhood mosques for photo reference: [Wikimedia Commons – Mosques in Abu Dhabi](https://commons.wikimedia.org/wiki/Category:Mosques_in_Abu_Dhabi) (e.g. Al Samha, Bahia, Bani Hashim). |
| **Period** | Two coexisting generations. **(i) Pre-2013 "legacy" mosques** **[O]**: central dome, one or two slender cylindrical or octagonal minarets with balconies, white or cream render, green or gold dome finials. **(ii) Post-2013 Emirati-vernacular mosques** **[S]**: flat roof, stout minaret, no dome below 300 worshippers. |
| **Vernacular sequence and character** **[S]** | <ul><li>Spatial sequence: portal, sahan (courtyard), riwaq (colonnade on the entrance façade), prayer hall, mihrab.</li><li>Character: "A flat-roofed prayer hall; a bold expression of the mihrab on the façade; a stout minaret, if present."</li></ul> |
| **Rules** **[S]** | <ul><li>Design module **4 m × 4 m**.</li><li>Single-storey male prayer hall: module-width-to-height ratio **1 : 1.5**, i.e. **6 m** floor-to-ceiling (AG38).</li><li>Minaret height ≤ **2.5 ×** prayer-hall external height. Minaret height-to-base-width ≤ **3.7 : 1**. Placed at the far end of the plot from qibla, preferably freestanding and on the right when facing qibla.</li><li>**Mosques under 300 worshippers shall not have domes.** Where a dome is allowed, it must be low, set back from the parapet, and ≤ **2 ×** parapet height.</li><li>Riwaq column spacing = 1 module (4 m), depth 1 module.</li><li>Façade "should appear solid": glazed doors and windows ≤ **16%** of the façade. Windows recessed and shaded, casement or fixed; mashrabiya on wet-area windows.</li><li>Rooftop MEP screened and set back ≥ **3 m** from the parapet.</li><li>Prayer space per worshipper: 0.75 × 1.2 m (male), 0.6 × 1.2 m (female). Split 85% male / 15% female.</li></ul> |
| **Colours** **[S]** | <ul><li>Natural-landscape palette, white to muted earth tones. No bright, glossy or reflective colours.</li><li>Desert context: Sand Dune `#F7EDD3`, Desert Sun `#DF8B1A`, Glittering Sand `#979381`.</li><li>Coastal context: Sandstone `#D1C9B5`, Coral White `#F9EEDE`.</li><li>Trims and mullions may use Heritage Red `#892004` / Oasis `#817F54`.</li></ul> |
| **Materials** | <ul><li>Render or stone</li><li>Sandstone paving in the sahan, brushed or honed **[S]**</li><li>Timber doors</li><li>Mashrabiya panels</li></ul> |
| **Dimensions (neighbourhood masjid, about 250 worshippers)** **[A]** | <ul><li>Male hall: 213 × 0.9 m² ≈ 192 m², i.e. **4 × 3 modules = 16 × 12 m**.</li><li>Female hall: about 27 m² (2 × 1 modules).</li><li>Riwaq: 16 × 4 m.</li><li>Hall interior 6 m; external height to parapet top ≈ 7.6–8 m.</li><li>Minaret about **15–16 m** with a base about 4.2–4.4 m square (ratio ≤3.7) or a 4 m octagon.</li><li>Ablution block and imam residence are single-storey, lower than the hall.</li><li>Plot about 40 × 35 m with a low wall or planting edge.</li></ul> |
| **Game-ready implementation** | <ul><li>**Geometry:** hall box with parapet, projecting mihrab bay on the qibla wall, riwaq colonnade (5 square columns plus beam), sahan slab with portal frame, minaret (square or octagonal shaft, 1 balcony ring, lantern, finial; 8–12 sides).</li><li>**Texture:** recessed window screens, joints.</li><li>**Budget:** about 2.5–3.5k tris including the minaret.</li><li>**Variants:** a legacy-dome variant (dome hemisphere at 12×8 segments ≈ 200 tris) is acceptable if the game wants variety, but label it as a "legacy" style and don't use it on new-looking districts.</li><li>**Minaret:** the strongest landmark for navigation. Keep a ≥ 1 km LOD2 silhouette (about 60 tris).</li></ul> |

### 2h. Street infrastructure

**Street families (USDM 2010, adopted by the Executive Council as the primary urban street manual)** **[S2]** ([CNU](https://www.cnu.org/publicsquare/lessons-street-design-abu-dhabi)):

| Family | Lanes |
|---|---|
| Boulevard | 3+3 |
| Avenue | 2+2 |
| Street | 1+1 |
| Access Lane | 1+1 or a single shared lane |

| Element | Values | Source / tag |
|---|---|---|
| **Lane widths** | <ul><li>Old main roads: 3.65 m.</li><li>USDM requirement: **3.3 m** for most vehicles, about 3.5 m for trucks.</li><li>Dedicated right-turn lanes: **4.0 m**.</li></ul> | [Zawya 2012](https://www.zawya.com/en/business/redesigned-streets-in-abu-dhabi-prove-safer-dsa2j841) **[S2]** |
| **Typical sections (lighting study using Abu Dhabi standards)** | <ul><li>**Boulevard:** 2 × 3.3 m plus a 3.5 m outer lane each side, 6 m median, 3 m frontage lane, 2.5 m lay-by.</li><li>**Avenue:** 3.3 m inner plus 3.5 m outer lanes each side, 6 m median.</li><li>**City Street:** 2 × 3.0 m plus 2.5 m lay-bys both sides.</li><li>**Access Lane:** 2 × 3.0 m.</li></ul> | [Anusha, Lobo & Bhavani (BITS Pilani Dubai / WSP), "Street Lighting Design … with Particular Reference to Abu Dhabi"](https://publications.scrs.in/chapter/pdf/view/374) **[S2]** |
| **Design speeds** | <ul><li>City boulevard 40 km/h (2010 proposal); commercial 60 km/h.</li><li>Tightened right turns force about 15 km/h.</li><li>The lighting study uses 60 km/h boulevards.</li></ul> | [The National 2010](https://www.thenationalnews.com/uae/transport/narrower-lanes-will-cut-speeding-1.511453) **[S2]** |
| **Street lighting** | <ul><li>Major arterials: 20 m poles at 80–95 m, median arrangement.</li><li>**Boulevards and avenues: 14 m poles at 55–69 m, median arrangement.** Avenue pedestrian realm: 10 m poles at 40 m.</li><li>**Streets and access lanes: 8–10 m poles at 40–45 m, single-sided.**</li><li>LED, 3000 K CCT referenced.</li></ul> | Same paper, Table 1 **[S2]** |
| **Kerbs** | <ul><li>Mawaqif colour code: turquoise/white = premium, turquoise/black = standard, yellow or grey = no parking. Turquoise line = resident permit.</li><li>Otherwise unpainted grey precast concrete **[O]**.</li><li>Kerb height 150 mm (footway), 200–250 mm barrier kerb on medians **[A]**.</li><li>Approximate paint colours: turquoise `#1FA7A8`, black `#1A1A1A`, white `#F2F2F2`, yellow `#F2C200` **[A]**.</li></ul> | [ADDC Mawaqif](https://www.addc.ae/en-US/residential/Pages/Understanding-Mawaqif.aspx), [Gulf News parking guide](https://gulfnews.com/living-in-uae/transport/abu-dhabi-parking-guide-mawaqif-fees-timings-permits-and-how-to-pay-1.500701843) **[S]** |
| **Medians** | <ul><li>6 m on avenues and boulevards **[S2]**. Residential 1+1 streets are often undivided or have a 1–2 m raised median **[O]**.</li><li>Planting: date palms (single row), ghaf and sidr in recent municipal schemes **[S]**.</li></ul> | See 2i |
| **Sidewalks** | <ul><li>The USDM sizes the pedestrian realm by context (density/land use) **[S2]**.</li><li>Residential streets: 2.5–3.5 m. Commercial parades: 4–6 m including the furnishing zone **[A]**.</li><li>Pavers: grey or buff interlocking concrete, 200×100 mm herringbone or 400×400 slabs; red-brown speed-zone paving on some roads **[O]**/**[S]** ([Gulf News](https://gulfnews.com/news/gulf/uae/traffic-transport/coloured-layer-on-abu-dhabi-roads-to-alert-drivers-on-new-speed-limit-1.739204)).</li></ul> | **[A]/[O]** |
| **Traffic signals** | <ul><li>Galvanised or grey octagonal pole with a cantilever mast arm (6–10 m) carrying 3-aspect heads over the lanes, plus near-side pole-mounted heads and a pedestrian signal **[O]**.</li><li>Overhead street-name signs with route numbers are fixed to signal mast arms and gantries at main intersections **[S]** ([Zawya 2015](https://www.zawya.com/en/press-release/to-date-99-percent-of-address-number-signs-have-been-mounted-and-97-percent-of-street-name-sign-foundationamp-xmsjp75u)).</li><li>Head height about 5.5–6.0 m to the bottom over the carriageway **[A]**.</li></ul> | **[O]/[S]** |
| **Street-name signs / smartpoles** | <ul><li>2014 address programme: a "smartpole" carrying up to 4 signs plus cabinet, camera, lights and QR code.</li><li>Six sign types 3–6 m tall; enamelled steel; rated for 160 km/h wind and 65 °C.</li><li>All signs bilingual Arabic/English.</li><li>Panel colour not documented; verify on Street View. Working assumption: blue panel `#1F4E8C`, white text **[A]**.</li></ul> | [The National 2014](https://thenationalnews.com/uae/street-signs-inside-the-ambitious-project-transforming-capital-1.249776) **[S2]** |
| **Road signs** | <ul><li>Bilingual: Arabic in Naskh script (commonly Boutros Advertisers Naskh), English in **Transport** typeface.</li><li>Guide signs: **blue** for inter-emirate routes, **green** within one emirate, **brown** for tourist/local places.</li><li>Regulatory and warning signs follow the Vienna-convention style (red-ring circles, red-bordered triangles, octagonal STOP with "قف").</li></ul> | [Wikipedia: Road signs in the UAE](https://en.wikipedia.org/wiki/Road_signs_in_the_United_Arab_Emirates) **[S2]** |
| **Bus shelters** | <ul><li>**(1) Enclosed air-conditioned glass box (2009 onward):** aluminium roof, heat-shielding glazing, automatic doors, 22 °C, 8 seats plus a wheelchair space plus 8 standing ([The National 2009](https://www.thenationalnews.com/uae/transport/coolest-bus-shelters-in-the-capital-1.515162)). The 2018 generation has an "Arabian/Islamic geometric design", **lengths 6 / 9 / 12 m** (≈12 / 22 / 30 standing), shaded seating outside the AC box, CCTV and a Hafilat top-up machine ([Gulf News 2018](https://gulfnews.com/uae/transport/100-new-ac-bus-shelters-for-abu-dhabi-city-1.2264975)).</li><li>**(2) Open solar shelters (Aug 2026):** 30 installed, including Khalifa City, Al Mushrif and MBZ, with solar lighting and digital passenger-information panels ([AD Mobility](https://admobility.gov.ae/en/news/itc-and-maan-launch-30-bus-shelters)).</li><li>Depth 2.0–2.5 m, height 2.8–3.2 m **[A]**.</li></ul> | **[S]/[S2]** |
| **Bollards, bins, benches, cabinets** | <ul><li>Bollards: stainless or dark-grey steel, Ø 150–200 mm, 0.9–1.0 m high, 1.2–1.5 m spacing at shopfront parking and crossings.</li><li>Litter bins: about 0.9–1.1 m.</li><li>Large wheeled communal bins (about 1,100 L) at villa-street corners.</li><li>Benches: concrete or steel-and-timber, mostly in parks and under shade structures.</li><li>Utility cabinets (power, telecom): beige or grey, 1.2–1.8 m H, 0.6–1.5 m W, on the verge.</li></ul> | **[O]/[A]** (no Abu Dhabi spec found; PRDM/USDM §8.7 "Street Furniture" exists but was not accessible) |

**Game-ready note (street kit):**
- Light pole 8–10 m: 150–250 tris. Twin-arm 14 m median pole: about 300.
- Signal mast arm assembly: about 600–900.
- Enclosed AC shelter (6 m): about 800–1,200. The glass is opaque-reflective, and the geometric panel is an opaque baked texture.
- Bollard 24–48. Bin about 60. Cabinet 12.
- Instance everything (GPU instancing / SRP batcher). Kerb paint is a UV-scrolled texture strip on the kerb mesh, so colour-coding is a material swap.

### 2i. Landscaping

| Species | Use in Abu Dhabi streets | Arrangement & dimensions **[A]** unless tagged | Game note |
|---|---|---|---|
| **Date palm** *Phoenix dactylifera* | Medians, villa frontages, mosque grounds. Khalifa Bin Shakhbout St scheme put "palm trees on the central island … and on the sides" **[S]** ([DMT](https://www.dmt.gov.ae/en/adm/Media-Centre/News/Abu-Dhabi-City-Municipality-completes-the-first-phase-of-beautification-of-Khalifa-Bin-Shakhbout-Str)). Listed in the ADMDR plant palette **[S]**. | Single row at 8–10 m c/c in medians. Trunk 5–8 m clear, crown Ø 5–6 m. Skirt trimmed, often with an uplight at the base. | Trunk 8-sided cylinder plus 10–14 frond cards ≈ 250–400 tris. Use 3 size variants. |
| **Ghaf** *Prosopis cineraria* | National tree. 8,467 planted in 2024 on running tracks, cycle paths, highways and green belts **[S]** ([Media Office](https://www.mediaoffice.abudhabi/en/infrastructure/abu-dhabi-city-municipality-plant-8000-ghaf-trees-across-abu-dhabi-island-and-mainland-in-2024/)). Planned 2026 corridors favour ghaf with cassia, neem, poinciana and pongamia **[S]** ([WAM](https://www.wam.ae/en/article/c0k0vdj-abu-dhabi-city-municipality-plant-5000-new-trees)). | 8–12 m c/c, irregular groups. Mature height 6–10 m, broad drooping canopy, grey-green `#7E8C64`. | Canopy as 2–3 clustered alpha-card blobs. Keep the alpha-test area small. |
| **Neem** *Azadirachta indica* | Street and park shade tree **[S]**. | 8–10 m c/c along sidewalks. 8–12 m tall, dense round canopy `#4F6B3A`. | Round card-cluster canopy. |
| **Sidr** *Ziziphus spina-christi* | Median planting (Al Mowadi St) **[S]** (DMT news via search). | Clusters, 5–8 m. | Reuse the neem mesh, scaled down and tinted. |
| **Poinciana** *Delonix regia* | Corridor and median accent **[S]**. | Feature trees at 10–12 m. Red bloom `#D3412C` in early summer. | Seasonal material swap. |
| **Conocarpus (Damas)** *C. lancifolius / erectus* | Very common clipped hedges and screens along compound walls. In 2014 it made up about 14.7% of planted trees in Abu Dhabi city **[S2]** ([ADM 2014 presentation](https://www.slideshare.net/slideshow/the-reality-of-damas-conocarpus-spp-planting-in-ad-city-2014/58654701)). Now discouraged because of root damage, but still everywhere in older villa streets **[S2]**/**[O]**. *C. erectus* is still in the ADMDR palette **[S]**. | Clipped hedge 1.5–3 m high, 0.8–1.2 m deep, immediately outside or above villa walls. Free-form 4–8 m trees in older streets. | Box hedge mesh (12 tris per segment) with a leaf texture. Biggest "Abu Dhabi villa street" signifier after the walls. |
| **Bougainvillea** | Cascading over compound walls and gates; ADMDR palette **[S]**. | Patches 2–4 m wide on wall tops. Magenta `#C2185B`, also white and orange. | Decal/card on the wall top. |
| **Hedge and shrub alternatives** | *Clerodendrum inerme*, *Leucophyllum frutescens*, *Dodonaea viscosa*, *Tecoma stans*, *Ficus microcarpa* (clipped) — all in the ADMDR palette **[S]**. | Medians 0.6–1.2 m. | Same hedge mesh, tinted. |
| **Groundcover** | Irrigated turf (paspalum) in older medians and parks **[O]**. Newer schemes use xeric beds: gravel or decomposed-granite mulch with succulents and grasses (*Pennisetum*, *Aloe*, *Agave* — ADMDR palette **[S]**). Unplanted verges are bare sand `#D9C7A1`. | Turf `#7FA046`, gravel `#B9AE98`. | Texture only. Use a 2-layer terrain splat (sand/gravel) plus turf decal planes. |

---

## 3. Façade colour palette and materials

| # | Name | Hex | sRGB | Use | Tag |
|---|---|---|---|---|---|
| 1 | Sand Dune | `#F7EDD3` | 247,237,211 | Primary wall render (villas, mosques) | [S] GSEC/ADMDR |
| 2 | Coral White | `#F9EEDE` | 249,238,222 | Trims, contemporary render, mosque coastal | [S] |
| 3 | Sandstone | `#D1C9B5` | 209,201,181 | Stone cladding, plinths, copings | [S] |
| 4 | Warm Beige Render | `#E3D3B5` | 227,211,181 | Apartment blocks, older villas | [A] |
| 5 | Desert Earth | `#D9C29A` | 217,194,154 | Traditional villa walls, compound walls | [A] |
| 6 | Limestone Cladding | `#D8C7A6` | 216,199,166 | Contemporary stone planes | [A] |
| 7 | Bronze Band | `#A8865F` | 168,134,95 | Cornice bands, fins, gate frames | [A] |
| 8 | Glittering Sand | `#979381` | 151,147,129 | Base course, shadow-side accents | [S] |
| 9 | Oasis | `#817F54` | 129,127,84 | Muted accent (doors, mullions) | [S] |
| 10 | Heritage Red | `#892004` | 137,32,4 | Rare accent (traditional doors/trims) | [S] |
| 11 | Dark Timber | `#4E3626` | 78,54,38 | Gates, lattice, doors | [S2]/[A] |
| 12 | Tinted Glazing | `#5E7A80` | 94,122,128 | Windows (render with a reflection probe) | [O]/[A] |

Supporting neutrals:
- Charcoal frames `#2E2E2E`
- Off-white car-shade fabric `#EDEBE4`
- Desert Sun `#DF8B1A` [S] (signage or ochre accent only)

**Materials list (one shared trim-sheet family):**
1. Sand-float render, fine grain (tileable 2 m), 3 colourways (1, 4, 5).
2. Smooth contemporary render (2).
3. Limestone/sandstone ashlar cladding, 600×300 and large-format 1200×600 joints (3, 6).
4. GRC moulding strip: cornice, sill, arch archivolt (trim sheet).
5. Aluminium window/door frames, bronze or charcoal, as a trim strip.
6. Tinted glass: opaque PBR with high smoothness and a reflection probe, no transparency.
7. Dark timber / timber-look gate and lattice (mashrabiya baked opaque pattern).
8. Aluminium louvres (normal-mapped quad; timber-look and charcoal).
9. ACP fascia panel (white/grey) and an emissive sign atlas.
10. Tensile fabric (car shades, canopies), white and sand.
11. Interlocking concrete pavers (grey, buff), precast kerb with a paint-mask channel.
12. Sand, gravel and turf ground set.

Every building material should take a vertex-colour **dust gradient** (base 0–1 m, `#C9B28A` at about 40%) and a roof-edge streak mask.

---

## 4. Documented buildings vs original archetypes

### 4.1 Accurate representations of documented buildings: **not recommended**

The sources above identify real, specific buildings and developments. Examples include Al Bandar, Saadiyat Beach Villas, the Al Reef clusters, the Yas Emirati housing, and named mosques (Al Samha, Bahia, Bani Hashim on Wikimedia Commons). Replicating any of them would:
- (a) require far more reference than links-only research provides;
- (b) risk architect and developer IP issues (Wikimedia notes UAE building photos are subject to copyright limits);
- (c) imply geographic accuracy the game doesn't need.

The only "real" content we should reproduce is **regulatory and generic street furniture**: lane widths, kerb colour codes, bilingual sign conventions, pole heights and spacing, and the AC shelter *type*. Even these should be drawn as generic designs, not copies of a manufacturer's product.

### 4.2 Original archetypes inspired by verified features: **recommended (build only these)**

Nine archetypes cover the districts. All dimensions are in metres; F2F means floor-to-floor.

**AD-V1 — Emirati G+1 Family Villa ("Khalifa")**
- **Plot and footprint:** plot 30 × 36 with a 3.0 m compound wall on all sides. Main house 20 W × 15 D, set 4 m behind the front wall.
- **Height:** G+1, F2F 4.2, parapet 1.3 (top ≈ 10.2 m incl. 0.45 plinth).
- **Front façade:** symmetrical, with a central double-height entrance portal 3.6 × 6.8 under a flat-arched GRC frame on two round columns. Four vertical windows per floor (1.4 × 2.2, recess 0.25), stone-clad ground-floor band to 1.2 m, and a projecting cornice at each floor line.
- **Roof:** parapet with a stepped cap at the corners, stair bulkhead 3 × 4 × 3, 3 AC boxes and 1 water tank.
- **Wall:** stone piers every 3.5 m; a 6 × 2.8 m solid timber-look vehicle gate with a lattice top panel; a 1.2 m pedestrian gate.
- **Majlis:** separate 8 × 6 × 5 m block beside the gate.
- **Car shade:** 6 × 6 × 2.8 m, sand fabric.
- **Material zones:** render (Sand Dune), stone base and piers (Sandstone), cornices (Bronze Band), frames (charcoal or bronze), gate (Dark Timber), hedge on top of the wall.
- **Budget:** about 2.6k tris house and majlis, about 0.5k wall and gates.

**AD-V2 — Contemporary Cubic Villa ("Bateen")**
- **Plot and footprint:** plot 30 × 30. Footprint about 19 × 14 formed by two stacked boxes: the ground-floor box 19 × 14, and the first-floor box 15 × 11 shifted to cantilever 2.5 m over the entrance.
- **Height:** F2F 3.9; edge band 0.4 instead of a tall parapet.
- **Façade:** full-height glazing panels (2.8 × 3.2) on the garden side. The street side is mostly solid with two slot windows (0.6 × 3.0) and a horizontal louvre band wrapping the first-floor box (one quad per face). The limestone feature wall is 7 × 7.8.
- **Roof:** terrace with a 4 × 4 pergola.
- **Wall:** 2.5 m wall in limestone, with a 5.5 m horizontal-slat aluminium gate (charcoal).
- **Material zones:** smooth render (Coral White), limestone cladding, charcoal frames and gate, timber-look louvres, tinted glass.
- **Budget:** about 2.0k tris.

**AD-V3 — Heritage-Revival Courtyard Villa ("Barjeel")**
- **Plot and footprint:** plot 30 × 36. L-shaped footprint 22 × 16 wrapping a 10 × 8 front courtyard visible through the gate.
- **Height:** G+1, F2F 4.3; parapet 1.3 plus triangular merlons (0.5 module).
- **Ground floor:** a 4-bay pointed-arch arcade (3.4 c/c, crown 4.6) on the courtyard side.
- **Wind tower:** one barjeel, 3 × 3 in plan, rising 3.5 above the roof, with 3 recessed slots per face.
- **Openings:** small deep windows (1.0 × 1.8, recess 0.35) with timber screens; a 2.0 × 3.2 studded timber main door in a deep stone surround; 4 projecting rain spouts.
- **Wall:** 3.0 m compound wall with a stepped coping.
- **Material zones:** sand-texture render (Desert Earth), Coral White trims, Dark Timber screens and door, Heritage Red door-frame accent (sparingly), Oasis accent.
- **Budget:** about 3.2k tris.

**AD-A1 — Shabiya Mixed Walk-up (G+4, shops below)**
- **Footprint and height:** 24 W × 18 D corner block. GF 5.0 (shops plus mezzanine band); 4 residential floors at F2F 3.3; parapet 1.2. Total ≈ 19.4 m plus a 3 m bulkhead.
- **Ground floor:** street fronts have 4 shop bays (6 m) with a 1.0 m fascia sign band and a 2 m steel canopy. A residential entrance bay (3 m) has a glass door and canopy.
- **Upper floors:** 4 bays per face, framed by projecting vertical pilasters (0.3) and floor bands. Each bay has a 1.6 × 1.5 window plus a 0.6 × 0.6 bath window, and alternate bays carry 1.3 m-deep balconies with solid parapets. Split-AC units sit on balconies.
- **Corner:** raised parapet plus a vertical glass strip.
- **Material zones:** body (Warm Beige), pilasters and bands (Coral White), GF granite columns (Glittering Sand), ACP fascia (white), reflective glazing.
- **Budget:** about 3.5k tris, built from kit pieces.

**AD-A2 — Residential Block on Pilotis (G+3, parking under)**
- **Footprint and height:** 22 × 16. The ground floor is an open car park (columns at 5.5 m grid, 3.0 clear) behind a perforated-metal or block screen 1.5 high. 3 residential floors at F2F 3.3, plus a roof with bulkhead, tanks and an AC row behind a 1.2 m parapet.
- **Façade:** punched windows (1.4 × 1.5) arranged in vertical bays, with a central stair core expressed as a full-height vertical strip of mashrabiya-pattern GRC (opaque baked texture). Entrance canopy in a recessed lobby.
- **Material zones:** body render (Sand Dune or light grey `#CFCBC4`), stair-strip GRC (Bronze Band), frames bronze, GF columns stone.
- **Budget:** about 2.8k tris.

**AD-C1 — Neighbourhood Parade (single storey plus mezzanine, colonnaded)**
- **Footprint and height:** 60 W × 14 D (ten 6 m bays, or a cut-down 4–6 bay version). Height 6.0 to parapet: shop 4.5 plus parapet band 1.5.
- **Colonnade:** 3.0 deep, with square columns 0.6 at 6 m. Sign zone is the parapet band (1.0 sign height, all aligned) per DMT rules.
- **Shopfronts:** glazed, 3.2 high, with an aluminium frame and a 2.4 glass door.
- **Ends and roof:** one end bay is a café with a fabric awning projecting beyond the colonnade. The roof carries 1 AC per bay behind the parapet.
- **Front:** 5.5 m nose-in parking strip with a turquoise/black kerb, and bollards at 1.5 m along the colonnade edge.
- **Material zones:** render body (Warm Beige), columns stone (Sandstone), parapet band (Coral White), sign atlas (emissive, original bilingual names), canopy fabric.
- **Budget:** about 2.5k tris for 10 bays.

**AD-M1 — Mixed-use Office/Residential Block (G+6, retail podium)**
- **Footprint and height:** 30 × 20. Podium GF plus mezzanine, 6.0 total, double-height showroom glazing. 6 upper floors at 3.6. Rooftop plant screen 3.0 set back 2 m.
- **Façade:** ribbon windows (1.8 high) between cladding bands. Vertical aluminium fins (0.4 deep at 1.5) on the west and east faces only.
- **Signage:** a building-top sign (≤ 2 m high, ≤ 75% width) on the main façade; a mezzanine clinic sign band.
- **Lobby:** recessed 4 m-wide lobby with a cantilever canopy.
- **Material zones:** ACP or stone cladding (`#D8CFC0`), accent panels (`#8C8478`), fins (Bronze Band), tinted glass, podium stone.
- **Budget:** about 3.5k tris.

**AD-R1 — Neighbourhood Masjid (Emirati vernacular, about 250 worshippers, no dome)**
- **Design rule:** 4 × 4 m module throughout.
- **Prayer hall:** 16 × 12 (4 × 3 modules), 6.0 interior, about 7.8 to parapet top, with a flat roof and simple parapet. A projecting mihrab bay (4 W × 2 D, 0.8 taller than the hall) sits on the qibla wall. Windows ≤ 16% of each façade, recessed 0.4, with mashrabiya.
- **Riwaq and sahan:** riwaq 16 × 4 along the entrance façade, with 5 square columns at 4 m. Sahan about 16 × 12 in sandstone paving with prayer-row lines, and a portal frame 4 W × 5 H at the plot entrance.
- **Minaret:** freestanding at the far end from qibla, 4.2 m-square base to a 3.2 m-octagonal shaft, 15.5 m total. One balcony ring and a lantern with a crescent finial.
- **Ancillary:** single-storey ablution and services wing (12 × 6 × 4.5). Low 1.2 m plot wall plus planting.
- **Material zones:** render (Sand Dune), stone base and portal (Sandstone), mullions and door frames (Oasis or Heritage Red), timber doors, roof MEP screen set back 3 m.
- **Budget:** about 3.0k tris.
- **Optional legacy variant AD-R1L:** central low dome (Ø 8, ≤ 2 × parapet height) plus a slender 25 m cylindrical minaret, for visual variety in "older" blocks only. Note that under current rules a dome requires 300+ worshippers, so scale the hall to 5 × 4 modules for this variant.

**AD-S1 — Air-conditioned Bus Shelter (generic, original design)**
- **Body:** 9.0 L × 2.4 D × 3.0 H. A 6.0 m enclosed glazed AC box with an automatic sliding door, an aluminium roof slab projecting 0.6 m on all sides, and a 3.0 m open shaded seating bay with a bench at one end.
- **Panels:** the roof fascia and end panels carry an *original* 8-point geometric pattern (opaque baked texture).
- **Fittings:** route-map panel, digital info screen (emissive), card top-up kiosk (box), rear-mounted AC condenser.
- **Variants:** 6 m and 12 m length variants, and an open solar version (no enclosure, PV roof texture, digital panel) for 2026-style stops.
- **Material zones:** aluminium (silver-grey `#B8BCC0`), opaque reflective glass, pattern panel (Sand Dune and Bronze Band), dark plinth.
- **Budget:** about 1.0k tris.

**Street kit to model alongside the archetypes (from 2h):**
- 9 m single-arm light pole and 14 m twin-arm median pole.
- Signal pole with 8 m mast arm, overhead bilingual street-name panel, and pedestrian head.
- Street-name smartpole (3–4.5 m).
- Bollard, litter bin, 1,100 L communal bin, utility cabinet, bench.
- Kerb modules with paint-mask UVs (grey, turquoise/white, turquoise/black, yellow).
- Palm (3 sizes), ghaf, neem/sidr, conocarpus hedge segment, bougainvillea wall-top card.

---

## 5. Verification still needed

Before final art lock, check these against Google Street View in Khalifa City A, MBZ and Al Mushrif:
- Exact compound-wall heights. No official figure was found; 2.5–3.0 m is observed practice.
- Street-name sign panel colour.
- Signal-head backplate and mast-arm colours.
- Typical sidewalk widths and paver colours.
- Bus-shelter panel colours.

The USDM and PRDM full texts were not retrievable here (mirror returned 403). If the team obtains them, replace the **[S2]** lane, median and sidewalk values with the manual's own tables.
