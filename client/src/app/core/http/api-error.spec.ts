import { HttpErrorResponse } from '@angular/common/http';
import { describeApiError, safeReturnUrl } from './api-error';

describe('safeReturnUrl', () => {
  it.each([
    ['/practice', '/practice'],
    ['/music-profile?tab=genres', '/music-profile?tab=genres'],
    [undefined, '/'],
    ['', '/'],
    ['https://evil.example.com', '/'],
    ['//evil.example.com', '/'],
    ['/\\evil.example.com', '/'],
  ])('%s -> %s', (input, expected) => {
    expect(safeReturnUrl(input)).toBe(expected);
  });
});

describe('describeApiError', () => {
  it('uses the problem title', () => {
    const error = new HttpErrorResponse({ status: 401, error: { title: 'Email or password is incorrect.' } });
    expect(describeApiError(error)).toBe('Email or password is incorrect.');
  });

  it('prefers the first validation message', () => {
    const error = new HttpErrorResponse({
      status: 400,
      error: { title: 'One or more validation errors occurred.', errors: { Email: ['Email is invalid.'] } },
    });
    expect(describeApiError(error)).toBe('Email is invalid.');
  });

  it('explains when the server is unreachable', () => {
    expect(describeApiError(new HttpErrorResponse({ status: 0 }))).toContain("Can't reach the server");
  });
});
