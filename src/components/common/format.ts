export const formatDate = (iso: string) =>
  new Date(iso + "T12:00:00").toLocaleDateString("es-CL", {
    weekday: "short",
    day: "2-digit",
    month: "short",
  });
