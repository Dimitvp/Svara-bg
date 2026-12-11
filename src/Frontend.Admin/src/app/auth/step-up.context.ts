import { HttpContextToken } from '@angular/common/http';

/** Marks a request as needing the X-Step-Up-Token header attached — see auth.interceptor.ts. */
export const WITH_STEP_UP = new HttpContextToken<boolean>(() => false);
