import * as L from 'leaflet';

export interface MarkerAnimationState {
  frameId: number | null;
  lastTripNumber?: string;
  lastRenderKey?: string;
  lastIsStopped?: boolean;
  isMapInteracting?: boolean;
}

/**
 * Prevents marker animation frames from fighting Leaflet zoom/pan CSS transitions.
 */
export function attachMapInteractionGuard(map: L.Map, state: MarkerAnimationState): void {
  map.on('zoomstart movestart', () => {
    state.isMapInteracting = true;
    if (state.frameId !== null) {
      cancelAnimationFrame(state.frameId);
      state.frameId = null;
    }
  });
  map.on('zoomend moveend', () => {
    state.isMapInteracting = false;
  });
}

/**
 * Computes compass bearing in degrees (0 = North, 90 = East, 180 = South, 270 = West).
 */
export function calculateMapBearing(lat1: number, lng1: number, lat2: number, lng2: number): number {
  const toRad = (d: number) => (d * Math.PI) / 180;
  const dLon = toRad(lng2 - lng1);
  const y = Math.sin(dLon) * Math.cos(toRad(lat2));
  const x =
    Math.cos(toRad(lat1)) * Math.sin(toRad(lat2)) -
    Math.sin(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.cos(dLon);
  return ((Math.atan2(y, x) * 180) / Math.PI + 360) % 360;
}

/**
 * Builds an Ola/Uber-style directional vehicle marker icon with an upright telemetry badge
 * and a heading-rotated live navigation puck.
 */
export function buildLiveVehicleIcon(
  plate: string,
  speed: number,
  isStopped: boolean,
  stopDuration: string,
  headingDeg: number
): L.DivIcon {
  const badgeText = isStopped
    ? `🛑 ${plate} (Stopped${stopDuration ? ': ' + stopDuration : ''})`
    : `🚚 ${plate} (${speed} km/h)`;
  const puckBg = isStopped ? '#ef4444' : '#10b981';
  const ringColor = isStopped ? '#b91c1c' : '#059669';
  const safeHeading = Number.isFinite(headingDeg) ? headingDeg : 0;

  // Directional navigation arrow + truck puck rotated along vehicle travel heading
  const arrowSvg = isStopped
    ? `<span style="font-size:11px;line-height:1;">🛑</span>`
    : `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" style="transform: rotate(${safeHeading}deg); transition: transform 0.6s ease-out;">
         <path d="M12 2L19 20L12 16.5L5 20L12 2Z" fill="#ffffff" stroke="#ffffff" stroke-width="1.5" stroke-linejoin="round"/>
       </svg>`;

  const badgeHtml = `
      <div style="position: relative; display: flex; flex-direction: column; align-items: center; pointer-events: auto; transform: translate(-50%, -100%);">
        <div class="live-veh-badge" style="background: #0f172a; color: ${isStopped ? '#fca5a5' : '#38bdf8'}; font-size: 10px; font-weight: 700; padding: 2px 8px; border-radius: 4px; white-space: nowrap; box-shadow: 0 2px 6px rgba(0,0,0,0.4); margin-bottom: 3px; border: 1px solid ${isStopped ? '#ef4444' : '#334155'}; font-family: monospace;">
          ${badgeText}
        </div>
        <div style="position: relative; width: 28px; height: 28px; display: flex; align-items: center; justify-content: center;">
          ${!isStopped ? `<div style="position: absolute; inset: -4px; border-radius: 50%; background: rgba(16,185,129,0.28); animation: ping 1.8s cubic-bezier(0,0,0.2,1) infinite;"></div>` : ''}
          <div style="position: relative; width: 26px; height: 26px; background: ${puckBg}; border: 2.5px solid #ffffff; border-radius: 50%; display: flex; align-items: center; justify-content: center; box-shadow: 0 0 0 2px ${ringColor}, 0 3px 8px rgba(0,0,0,0.5);">
            ${arrowSvg}
          </div>
        </div>
      </div>
    `;

  return L.divIcon({
    className: 'exact-truck-pin',
    html: badgeHtml,
    iconSize: [0, 0],
    iconAnchor: [0, 0]
  });
}

/**
 * Updates an existing live vehicle marker's badge text and arrow rotation in-place
 * without destroying its DOM node, eliminating Leaflet divIcon flicker on polls.
 */
export function updateLiveVehicleMarkerInPlace(
  marker: L.Marker,
  plate: string,
  speed: number,
  isStopped: boolean,
  stopDuration: string,
  headingDeg: number,
  state: MarkerAnimationState
): void {
  const el = marker.getElement();
  if (!el || state.lastIsStopped !== isStopped) {
    state.lastIsStopped = isStopped;
    marker.setIcon(buildLiveVehicleIcon(plate, speed, isStopped, stopDuration, headingDeg));
    return;
  }

  const badgeEl = el.querySelector('.live-veh-badge') as HTMLElement | null;
  if (badgeEl) {
    const newText = isStopped
      ? `🛑 ${plate} (Stopped${stopDuration ? ': ' + stopDuration : ''})`
      : `🚚 ${plate} (${speed} km/h)`;
    if (badgeEl.textContent?.trim() !== newText) {
      badgeEl.textContent = newText;
    }
  }

  const svgEl = el.querySelector('svg') as SVGElement | null;
  if (svgEl) {
    const safeHeading = Number.isFinite(headingDeg) ? headingDeg : 0;
    svgEl.style.transform = `rotate(${safeHeading}deg)`;
  }
}

/**
 * Smoothly glides a Leaflet marker from `from` to `to` using requestAnimationFrame
 * so vehicle movement looks continuous like Ola/Uber instead of jumping on each poll.
 */
export function animateMarkerSmoothly(
  marker: L.Marker,
  from: [number, number],
  to: [number, number],
  durationMs: number,
  state: MarkerAnimationState
): void {
  if (state.frameId !== null) {
    cancelAnimationFrame(state.frameId);
    state.frameId = null;
  }

  const dLat = to[0] - from[0];
  const dLng = to[1] - from[1];
  const distDeg = Math.hypot(dLat, dLng);

  // Snap immediately if user is zooming/panning, stationary (< ~1m), or huge jump (> ~50km, e.g. trip switch)
  if (state.isMapInteracting || distDeg < 0.00001 || distDeg > 0.5 || typeof requestAnimationFrame === 'undefined') {
    marker.setLatLng(to);
    return;
  }

  const startTime = performance.now();
  const step = (now: number) => {
    if (state.isMapInteracting) {
      marker.setLatLng(to);
      state.frameId = null;
      return;
    }
    const elapsed = now - startTime;
    const t = Math.min(1, elapsed / durationMs);
    // Smooth linear-to-ease glide so consecutive 4s polls flow continuously
    const eased = t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
    marker.setLatLng([from[0] + dLat * eased, from[1] + dLng * eased]);

    if (t < 1) {
      state.frameId = requestAnimationFrame(step);
    } else {
      state.frameId = null;
    }
  };

  state.frameId = requestAnimationFrame(step);
}
