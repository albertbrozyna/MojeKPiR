import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE, headers, budgets } from './lib.js';

export const options = {
  vus: Number(__ENV.VUS || 5),
  duration: __ENV.DURATION || '30s',
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<' + budgets.lista],
  },
};

export default function () {
  const res = http.get(`${BASE}/api/v1/kontrahenci?page=1&pageSize=50`, { headers: headers() });
  check(res, { 'status 2xx': (r) => r.status >= 200 && r.status < 300 });
  sleep(0.2);
}
