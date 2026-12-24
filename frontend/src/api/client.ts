import axios from "axios";

export const apiClient = axios.create({
  // Requests stay on the frontend's own origin; the server (Vite proxy in development) forwards /api to the backend.
});

apiClient.interceptors.response.use(
  (response) => response,
  (error) => {
    if (error.response?.status === 401) {
      localStorage.removeItem("username");
      localStorage.removeItem("role");
      window.dispatchEvent(new Event("auth:changed"));
    }
    return Promise.reject(error);
  }
);