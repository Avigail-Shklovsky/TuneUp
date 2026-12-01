// Mirror the API's DTOs (TuneUp.Application.Auth).

export interface User {
  id: string;
  email: string;
  displayName: string;
  role: 'User' | 'Admin';
}

export interface AuthResponse {
  accessToken: string;
  expiresAt: string;
  user: User;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface RegisterRequest {
  email: string;
  password: string;
  displayName: string;
}

/** RFC 9457 problem details returned by the API on errors. */
export interface ApiProblem {
  title?: string;
  status?: number;
  code?: string;
  errors?: Record<string, string[]>;
}
