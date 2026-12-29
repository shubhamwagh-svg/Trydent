/**
 * TEMPORARY, hard-coded: 20 ft slots per block from the live api/parking-spots (949 spots on 18 Dec 2026, every one
 * maxTier 4), ground slots and with tiers. Shown on the Yard Map's "20 ft Slots" card. Remove this file and that card
 * when the screen counts them from the live data.
 */
export const TIERS_PER_SLOT = 4;
export const BLOCK_SLOTS_20FT: { block: string; slots: number }[] = [
  { block: 'A', slots: 80 },
  { block: 'B', slots: 115 },
  { block: 'C', slots: 183 },
  { block: 'D', slots: 240 },
  { block: 'E', slots: 55 },
  { block: 'F', slots: 53 },
  { block: 'G', slots: 54 },
  { block: 'H', slots: 68 },
  { block: 'I', slots: 86 },
];
/** CX 6, DX 5, EX 4: small areas outside blocks A–I. */
export const EXTRA_SLOTS_20FT = 15;
export const TOTAL_SLOTS_20FT = BLOCK_SLOTS_20FT.reduce((n, b) => n + b.slots, 0) + EXTRA_SLOTS_20FT;
