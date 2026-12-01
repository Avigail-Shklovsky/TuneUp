import { HttpErrorResponse } from '@angular/common/http';
import { ApiProblem } from '../auth/auth.models';

/** Turns an HTTP error from the API into one sentence a user can read. */
export function describeApiError(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) {
    return 'Something went wrong. Please try again.';
  }

  if (error.status === 0) {
    return "Can't reach the server. Check your connection and try again.";
  }

  const problem = error.error as ApiProblem | null;

  // Model validation errors: { errors: { Password: ["..."], ... } }
  const firstValidationMessage = problem?.errors ? Object.values(problem.errors).flat()[0] : undefined;

  return firstValidationMessage ?? problem?.title ?? 'Something went wrong. Please try again.';
}

/** Accepts only same-site paths like "/practice", so a crafted ?returnUrl= can't send users to another site. */
export function safeReturnUrl(url: string | null | undefined): string {
  return url && url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/\\') ? url : '/';
}
