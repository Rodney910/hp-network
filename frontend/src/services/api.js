export const API_BASE = "https://localhost:7289/api"; // reemplaza puerto real

export async function healthCheck() {
  const res = await fetch(`${API_BASE}/health`);
  return res.json();
}
