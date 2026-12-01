import { describeSpotifyResult } from './spotify.service';

describe('describeSpotifyResult', () => {
  it('confirms a successful connection', () => {
    expect(describeSpotifyResult('connected', undefined)).toContain('Spotify connected');
  });

  it('explains a known error reason', () => {
    expect(describeSpotifyResult('error', 'spotify.access_denied')).toContain("wasn't connected");
  });

  it('falls back for an unknown reason', () => {
    expect(describeSpotifyResult('error', 'something.new')).toBe("Couldn't connect Spotify. Please try again.");
  });

  it('shows nothing without a result', () => {
    expect(describeSpotifyResult(undefined, undefined)).toBeNull();
  });
});
