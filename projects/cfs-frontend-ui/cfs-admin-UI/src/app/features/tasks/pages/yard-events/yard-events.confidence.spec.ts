import { describe, expect, it } from 'vitest';
import { mapYardEvent } from './yard-events.component';

describe('Yard Events: OCR confidence', () => {
  it('shows containerConfidence as a whole percent', () => {
    expect(mapYardEvent({ containerConfidence: 0.9395 }).confidence).toBe(94);
    expect(mapYardEvent({ containerConfidence: 87.2 }).confidence).toBe(87);
    expect(mapYardEvent({}).confidence).toBeNull();
  });
});
