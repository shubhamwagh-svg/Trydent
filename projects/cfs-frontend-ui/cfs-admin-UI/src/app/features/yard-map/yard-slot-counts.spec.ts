import { BLOCK_SLOTS_20FT, EXTRA_SLOTS_20FT, TIERS_PER_SLOT, TOTAL_SLOTS_20FT } from './yard-slot-counts';

describe('20 ft slot counts (hard-coded from the live parking spots)', () => {
  it('949 slots: 934 in blocks A to I and 15 others; 3,796 with 4 tiers', () => {
    expect(BLOCK_SLOTS_20FT.map((b) => b.block).join('')).toBe('ABCDEFGHI');
    expect(TOTAL_SLOTS_20FT - EXTRA_SLOTS_20FT).toBe(934);
    expect(TOTAL_SLOTS_20FT).toBe(949);
    expect(TOTAL_SLOTS_20FT * TIERS_PER_SLOT).toBe(3796);
  });
});
