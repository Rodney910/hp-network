const BASE_URL = "https://localhost:7289/api";

export async function getHome() {
  const response = await fetch(`${BASE_URL}/home`);

  if (!response.ok) {
    throw new Error("Failed to fetch home data");
  }

  return await response.json();
}
