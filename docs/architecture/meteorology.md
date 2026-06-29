# Meteorology Reference

This is the domain reference for quantities that can be derived from the BME680 stream. The implemented code lives in `src/Domain/MeteoStation.Meteorology`: `MeteorologyCalculator` handles per-reading thermodynamic, pressure, comfort, and gas-proxy metrics, while `MeteorologyTimeSeriesAnalyzer` handles rolling statistics, correlations, profiles, and event-style assessments from windows of readings.

Not every physically possible quantity below is necessarily surfaced in every UI view or JSON response. Treat the sections as the calculation vocabulary and guardrails for future work; implemented metrics should keep the same caveats about model assumptions, gas-proxy uncertainty, and single-point sensor identifiability.

Treat the BME680 stream as

[
x(t)={T(t), RH(t), p(t), R_g(t)}
]

where (T) is temperature, (RH) relative humidity, (p) station/static pressure, and (R_g) gas-sensor resistance. Bosch describes the BME680 as a 4-in-1 temperature, humidity, pressure, and gas sensor; the gas signal is fundamentally resistance, not a direct gas concentration. ([Bosch Sensortec][1])

The “totality” is mathematically infinite, because any computable function of the time series is derivable: averages, derivatives, Fourier spectra, rolling quantiles, event counts, arbitrary nonlinear transforms, machine-learning embeddings, and so on. The useful answer is a **generating basis**: once you have the quantities below, most sensible atmospheric, comfort, air-density, altitude, and event metrics are just combinations of them.

## 1. What is directly established

From one correct BME680 data stream you can directly establish the local sensor-state time series:

[
T(t),\quad RH(t),\quad p(t),\quad R_g(t)
]

plus time stamps, sampling interval, missing samples, measurement flags, heater settings, oversampling/filter settings, and raw/compensated values if you read registers. Bosch notes that uncompensated temperature, pressure, and humidity values must be converted with stored device compensation parameters, and the gas ADC/range values are converted into compensated gas resistance in ohms. ([Bosch Sensortec][1])

Important caveat: BME680 temperature is the sensor/PCB-adjacent temperature, not a direct measurement of true room air temperature; Bosch explicitly notes that the internal temperature depends on PCB temperature, self-heating, and ambient temperature, and is typically above ambient. ([Bosch Sensortec][1])

Also, “high frequency” is bounded by physics and configuration. Pressure can be sampled much faster than humidity or gas; Bosch lists possible pressure sampling around 157–182 Hz at lowest oversampling, humidity response around 8 s, and gas response ranging from sub-second continuous mode to much slower low-power modes. ([Bosch Sensortec][1])

## 2. Full moist-air psychrometric state

Once you know (T), (RH), and (p), you can compute nearly the entire one-point thermodynamic state of moist air, subject to the chosen saturation-vapor-pressure formula.

Let (T_C) be °C, (T_K=T_C+273.15), (H=RH/100), (p) in hPa unless stated otherwise, and (\epsilon=R_d/R_v\approx0.622).

A common WMO-style saturation vapor pressure over liquid water is:

[
e_s(T_C)=6.112\exp\left(\frac{17.62T_C}{243.12+T_C}\right)\ \mathrm{hPa}
]

and over ice:

[
e_i(T_C)=6.112\exp\left(\frac{22.46T_C}{272.62+T_C}\right)\ \mathrm{hPa}.
]

Only report ice saturation pressure for subfreezing air, and only report frost point when the actual vapor pressure can be saturated over ice at or below 0 °C. For warm, moist indoor air, inverting the ice equation can produce a positive mathematical extrapolation; that is not a physical frost point and should be displayed as not applicable.

Different accepted formulas exist; Vömel’s review lists WMO/CIMO, Goff-Gratch, Hyland-Wexler, Buck, Sonntag, Murphy-Koop, and other formulations, and notes that the choice matters more at very low temperatures. ([eas.ualberta.ca][2])

From that:

[
e = H e_s
]

is **actual vapor pressure**.

[
VPD=e_s-e=e_s(1-H)
]

is **vapor-pressure deficit**, very useful for plants, drying, comfort, evaporation potential, and mold risk.

[
\gamma=\ln(e/6.112)
]

[
T_d=\frac{243.12\gamma}{17.62-\gamma}
]

is **dew-point temperature** over liquid water.

Then:

[
p_d=p-e
]

is dry-air partial pressure.

[
r=\frac{\epsilon e}{p-e}
]

is water-vapor mixing ratio, kg water vapor per kg dry air.

[
q=\frac{r}{1+r}=\frac{\epsilon e}{p-(1-\epsilon)e}
]

is specific humidity.

[
\rho_v=\frac{e_{Pa}}{R_vT_K}
]

is absolute humidity in kg/m³; multiply by 1000 for g/m³.

[
\rho_d=\frac{p_{Pa}-e_{Pa}}{R_dT_K}
]

is dry-air density.

[
\rho=\rho_d+\rho_v
]

is moist-air density.

NOAA’s READY moisture calculator explicitly treats air temperature, dew point/wet bulb/RH, absolute humidity, mixing ratio, vapor pressure, and saturation vapor pressure as mutually convertible atmospheric moisture quantities, with near-sea-level approximation limits. ([ready.noaa.gov][3])

## 3. Derived humidity and condensation facts

From (T,RH,p), you can derive:

| Metric                                   | Meaning                                                         |
| ---------------------------------------- | --------------------------------------------------------------- |
| Dew point (T_d)                          | Surface temperature at which condensation begins, approximately |
| Frost point                              | Ice-equilibrium equivalent below freezing, otherwise not applicable |
| Dew-point depression (T-T_d)             | Dryness margin                                                  |
| Condensation risk                        | Whether any known surface temperature is below (T_d)            |
| Vapor-pressure deficit                   | Drying / transpiration stress                                   |
| Absolute humidity                        | Water mass per m³                                               |
| Mixing ratio                             | Water mass per dry-air mass                                     |
| Specific humidity                        | Water mass per moist-air mass                                   |
| Relative humidity at another temperature | (RH_2=100,e/e_s(T_2)), assuming water vapor unchanged           |
| Saturation deficit                       | How much vapor must be added to reach saturation                |
| Moisture exposure integral               | (\int RH,dt), (\int e,dt), or time above a humidity threshold   |

These are deterministic once you choose the vapor-pressure equation.

## 4. Psychrometric-chart quantities

The BME680 gives enough to locate the air parcel on a psychrometric chart. From that point you can compute:

[
h \approx c_{pd}T_C + r(L_{v0}+c_{pv}T_C)
]

which is **specific enthalpy of moist air** per kg dry air.

You can also compute **wet-bulb temperature** by solving a psychrometric equation for (T_w), **adiabatic saturation temperature**, **saturation mixing ratio**, **moist-air heat capacity**, and **latent/sensible heat fractions**. NOAA/NWS defines wet-bulb temperature as the temperature of adiabatic saturation, lower than dry-bulb temperature except at saturation. ([National Weather Service][4])

## 5. Air density, molecular, and gas-law quantities

From (T,p,e):

[
T_v=T_K\frac{1+r/\epsilon}{1+r}
]

is **virtual temperature**. AMS defines virtual temperature as the temperature dry air would have if its pressure and density equaled that of the moist sample, allowing use of the dry-air equation of state for moist air. ([glossary.ametsoc.org][5])

Then:

[
\rho=\frac{p}{R_dT_v}
]

is moist-air density.

You can also compute:

* total molar density: (n=p/(RT))
* water-vapor molar density: (n_v=e/(RT))
* water-vapor molecule count per m³: (N_A e/(RT))
* dry-air mole fraction: (1-e/p)
* water-vapor mole fraction: (e/p)
* mean molar mass of moist air, assuming standard dry-air composition
* oxygen partial pressure, **only if** you assume normal dry-air oxygen fraction:

[
p_{O_2}\approx0.2095(p-e)
]

That last one is not a direct oxygen measurement. It is a model-derived estimate that fails in fires, sealed rooms, industrial atmospheres, altitude chambers, or any nonstandard gas mixture.

## 6. Potential temperature and atmospheric-thermodynamic indices

From (T,p,RH), you can derive parcel thermodynamic quantities:

[
\theta=T_K\left(\frac{p_0}{p}\right)^\kappa
]

where (p_0=1000\ \mathrm{hPa}) and (\kappa=R_d/c_{pd}). AMS defines potential temperature as the temperature an unsaturated dry-air parcel would have if brought adiabatically to a standard pressure, typically 100 kPa. ([glossary.ametsoc.org][6])

You can also compute:

* virtual potential temperature (\theta_v)
* equivalent potential temperature (\theta_e)
* wet-bulb potential temperature
* lifted condensation level, approximately from (T) and (T_d)
* parcel condensation threshold
* moist static energy, if height (z) is known:

[
MSE \approx c_pT + gz + L_vq
]

These are parcel-model quantities, not full atmospheric stability. A single sensor gives no vertical profile, so it cannot determine CAPE, CIN, lapse rate, inversion strength, boundary-layer depth, or true convective stability without external vertical data.

## 7. Pressure altitude, height change, and vertical motion

From pressure alone you can compute **ISA pressure altitude**: the altitude in the International Standard Atmosphere that corresponds to the measured station pressure. NWS gives a pressure-altitude calculator using uncorrected station pressure, and its published equation uses station pressure in millibars relative to 1013.25 hPa. ([National Weather Service][7])

A common metric form is:

[
z_{ISA}=44330.8\left[1-\left(\frac{p}{101325}\right)^{0.190263}\right]\ \mathrm{m}
]

This is not guaranteed to be true geometric altitude. It is a standard-atmosphere coordinate.

For **relative vertical displacement**, the hypsometric equation gives:

[
\Delta z=\frac{R_d\bar T_v}{g}\ln\left(\frac{p_1}{p_2}\right)
]

So from a moving BME680 you can infer elevator motion, floor changes, climb/descent, or drone altitude change, especially over short intervals where synoptic pressure drift is negligible. Bosch lists indoor navigation, floor detection, elevator detection, and vertical velocity as BME680/BSEC applications. 

Approximate vertical speed:

[
w_z \approx -\frac{R_dT_v}{gp}\frac{dp}{dt}
]

But at a fixed site, (dp/dt) is weather pressure tendency, not vertical motion. On a moving platform, pressure changes combine weather, motion, and dynamic pressure effects.

## 8. Sea-level pressure and altimeter setting

If you know sensor elevation (z), you can reduce station pressure to approximate mean sea-level pressure:

[
p_{MSL}\approx p\exp\left(\frac{gz}{R_d\bar T_v}\right)
]

or use a standard-atmosphere pressure reduction. Without known altitude, **you cannot uniquely derive sea-level pressure** from a single BME680. Pressure (p) is degenerate: a low-pressure storm near sea level and normal pressure at higher altitude can produce similar station pressure.

You can also derive:

* pressure tendency: (dp/dt), 1-hour/3-hour tendency
* pressure tendency class: rising, falling, steady
* pressure anomaly relative to local baseline
* barometric trend features for weather nowcasting
* pressure-wave / microbarometric features, within sensor bandwidth and noise

## 9. Density altitude and aviation/performance quantities

From (T,p,RH), you can compute actual moist-air density (\rho), then find the ISA altitude where the standard atmosphere has the same density. That is **density altitude**. NWS density-altitude calculations use air temperature, station pressure, and dew point; their documentation first computes vapor pressure and virtual temperature, then density altitude. ([National Weather Service][8])

This gives:

* density altitude
* relative air density
* engine/propeller/aerodynamic performance proxy
* ballistics air-density correction
* drone lift margin proxy
* HVAC air-mass-flow correction, if flow is known

Again: it is a model-derived performance coordinate, not actual height.

## 10. Human comfort and heat-stress indices

From (T) and (RH), and sometimes (p), you can compute:

* heat index
* humidex
* apparent temperature, shade/no-wind versions
* wet-bulb temperature
* dew-point comfort class
* dehydration / heat-stress warning proxies
* indoor comfort zones
* humidifier/dehumidifier control error
* condensation/mold-risk indices

NOAA/NWS heat index uses temperature and relative humidity; the Rothfusz regression is applied in the relevant hot/humid range, with NOAA noting it is not valid outside the range of the underlying Steadman data. ([wpc.ncep.noaa.gov][9])

You cannot compute full thermal comfort such as PMV/PPD rigorously from BME680 alone, because that needs mean radiant temperature, air velocity, clothing insulation, metabolic rate, and often occupancy context.

## 11. Gas-resistance and VOC-related quantities

The BME680 gas channel gives a metal-oxide gas-sensor response, not a chromatograph. Bosch states that the BME680 reacts to most VOCs and many indoor contaminants, but one exception is CO₂; the raw gas signal is resistance, and higher concentrations of reducing VOCs generally lower resistance. 

Directly derivable gas features include:

[
G_g=1/R_g
]

gas conductance,

[
\log R_g
]

log-resistance,

[
R_g/R_{baseline}
]

baseline-normalized resistance,

[
\Delta\log R_g=\log R_g-\log R_{baseline}
]

relative gas-load proxy,

plus slopes, recovery times, peak height, area under event curves, rolling minima/maxima, and cross-correlations with (T) and (RH).

With Bosch BSEC you can derive algorithmic virtual outputs such as IAQ. The BME680 datasheet says BSEC provides an IAQ index from 0 to 500 with resolution 1, and Bosch’s BSEC page says the library performs higher-level signal processing/fusion for BME680, including ambient temperature, ambient relative humidity, pressure, and IAQ level. ([Bosch Sensortec][1])

Possible BSEC-derived or BSEC-like quantities:

* IAQ index, 0 clean to 500 heavily polluted
* static IAQ
* IAQ accuracy/status, often 0–3
* gas percentage or history-normalized pollution index
* eCO₂ equivalent, if BSEC output is enabled
* bVOC equivalent, if BSEC output is enabled
* stabilization/run-in status
* humidity-compensated gas index
* long-term baseline and drift-corrected gas response

But the eCO₂ number is not measured CO₂. Bosch community support states that BME680 is a TVOC sensor, not a CO₂ sensor, and BSEC outputs remain proportional to detected total VOC behavior, not to true CO₂ concentration. ([Bosch Sensortec Community][10])

## 12. Event detection from high-frequency time series

With high-frequency (T,RH,p,R_g), you can probabilistically detect events:

| Event class               | Observable signature                                                     |
| ------------------------- | ------------------------------------------------------------------------ |
| Door/window opening       | pressure pulse, humidity/temperature step, VOC dilution                  |
| HVAC cycle                | periodic (T/RH) changes, pressure shifts                                 |
| Human presence            | humidity rise, temperature rise, VOC rise, possible pressure disturbance |
| Cooking/cleaning          | strong (R_g) drop or VOC-index rise                                      |
| Shower/humidifier         | RH, vapor pressure, dew point, absolute humidity jump                    |
| Dehumidifier/AC           | vapor pressure and dew point drop                                        |
| Elevator/stairs           | coherent pressure change convertible to relative height                  |
| Weather front             | pressure tendency, humidity/temperature shift                            |
| Rain nearby               | pressure tendency plus humidity/dew-point behavior, not direct proof     |
| Ventilation effectiveness | VOC decay constant, humidity decay constant                              |
| Sensor enclosure issue    | lagged response, suppressed variance, self-heating signature             |

These are probabilistic because multiple physical causes can produce similar scalar signatures.

## 13. Time-series metrics: all provable numerical facts about the stream

For any channel (y(t)\in{T,RH,p,R_g,e,\rho,T_d,\ldots}), you can compute:

* mean, median, min, max, range
* variance, standard deviation, RMS
* quantiles and percentiles
* rolling averages and exponential moving averages
* gradients (dy/dt), accelerations (d^2y/dt^2)
* integrals: degree-hours, humidity-hours, IAQ-hours, VOC-exposure area
* threshold exceedance duration
* event frequency and recurrence interval
* autocorrelation and decorrelation time
* cross-correlation among (T,RH,p,R_g)
* power spectral density
* Allan variance / sensor noise characterization
* change points and regime states
* diurnal cycle amplitude and phase
* baseline drift
* hysteresis loops, for example (R_g) versus (RH)
* lag estimates, for example VOC response delay after humidity change
* compressibility-like pressure fluctuations
* anomaly scores relative to learned baseline

These are “provable” facts about the measured stream, not necessarily unique facts about the outside world.

## 14. Useful secondary physical properties under standard-air assumptions

With (T,p,RH), and assuming ordinary Earth air composition, you can estimate:

* speed of sound in humid air
* dynamic viscosity, kinematic viscosity
* thermal conductivity
* thermal diffusivity
* Prandtl number
* Reynolds-number correction factors, if a length/velocity is supplied
* air refractivity for optical/radio propagation
* radio refractivity (N), using (p,T,e)
* boiling point of water at local pressure: solve (e_s(T_b)=p)
* evaporation potential from VPD
* drying time proxies
* static pressure force on a known area: (F=pA)
* buoyancy of an object of known volume: (F_b=\rho gV)

These are not direct measurements of viscosity, refractivity, or boiling point. They are model outputs from standard thermophysical formulas.

## 15. What is only probabilistic, not provable

A single BME680 can support probabilistic inference about:

* indoor air quality category
* total reducing-gas/VOC load
* ventilation rate, if room volume/mixing model is known
* occupancy likelihood
* cooking/cleaning/solvent events
* mold growth risk
* condensation risk on known surfaces
* local weather trend
* storm/front passage probability
* floor/elevator movement
* approximate cloud-base proxy from surface (T) and dew point
* short-range barometric weather nowcast
* device health and sensor fouling
* sensor enclosure airflow quality
* gas source decay and removal constants

All of these require priors, calibration, environmental assumptions, or external context.

## 16. What cannot be derived from one BME680 alone

You cannot provably derive:

* wind speed or direction
* rainfall, snowfall, precipitation rate
* solar radiation
* mean radiant temperature
* UV index
* cloud cover
* visibility
* particulate matter / PM2.5 / PM10
* ozone concentration
* carbon monoxide concentration
* true CO₂ concentration
* methane concentration
* individual VOC species
* exact TVOC mass concentration without calibration mixture
* oxygen depletion in abnormal atmospheres
* absolute altitude without a pressure datum or elevation reference
* sea-level pressure without station elevation/model
* weather map state
* horizontal pressure gradient
* vertical temperature profile
* lapse rate
* CAPE/CIN
* boundary-layer height
* turbulence fluxes
* room air-exchange rate without a volume/mixing/source model
* human health outcome
* exact source identity of VOC events
* whether the sensor is indoors or outdoors, unless inferred from patterns

The core reason is identifiability: one point sensor gives four scalar observables. Many external states map to the same (T,RH,p,R_g).

## 17. Clean classification

**Provable from the data alone:** direct readings, timestamps, all mathematical transforms, all time-series statistics, gas resistance features, and algorithmic outputs if the algorithm is specified.

**Provable inside a physical model:** dew point, vapor pressure, absolute humidity, mixing ratio, air density, virtual temperature, potential temperature, pressure altitude, density altitude, wet-bulb temperature, enthalpy, VPD, condensation thresholds.

**Probabilistic:** IAQ meaning, VOC load, eCO₂/bVOC equivalents, occupancy, ventilation, weather nowcast, floor changes, source events, mold risk, heat-stress risk.

**Not derivable:** exact gas composition, true CO₂, PM, wind, rain, radiation, cloud state, spatial gradients, absolute altitude without reference, sea-level pressure without height, and full atmospheric stability.

So the BME680 plus high-rate logging gives you a very strong **single-point moist-air thermodynamic station plus a nonselective MOX gas-response channel**. It fully constrains many local thermodynamic quantities, gives excellent pressure-derived relative-height and density metrics, and gives useful but nonunique air-quality/event probabilities.

[1]: https://www.bosch-sensortec.com/media/boschsensortec/downloads/datasheets/bst-bme680-ds001.pdf "BME680 Datasheet"
[2]: https://www.eas.ualberta.ca/jdwilson/EAS372_13/Vomel_CIRES_satvpformulae.html "Water Vapor Pressure Formulations"
[3]: https://www.ready.noaa.gov/READYmoistcal.php "READY Tools - Moisture Calculator"
[4]: https://www.weather.gov/source/zhu/ZHU_Training_Page/definitions/dry_wet_bulb_definition/dry_wet_bulb.html "Temperature - Dry Bulb/Web Bulb/Dew Point"
[5]: https://glossary.ametsoc.org/wiki/virtual-temperature/ "virtual temperature - Glossary of Meteorology"
[6]: https://glossary.ametsoc.org/wiki/potential-temperature/ "potential temperature - Glossary of Meteorology"
[7]: https://www.weather.gov/epz/wxcalc_pressurealtitude "Pressure Altitude Calculator"
[8]: https://www.weather.gov/epz/wxcalc_densityaltitude "Density Altitude Calculator"
[9]: https://www.wpc.ncep.noaa.gov/html/heatindex_equation.shtml "Heat Index Equation"
[10]: https://community.bosch-sensortec.com/mems-sensors-forum-jrmujtaw/post/explanation-on-static-iaq-breath-voc-and-co2-equivalent-oe2xLhefJakKSLE "Explanation on static IAQ, breath VOC and CO2 equivalent"
