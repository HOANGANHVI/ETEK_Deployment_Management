/**
 * Which data the UI shows. Chosen at build/dev time (VITE_DATA_SOURCE=demo|sys), never silently switched at runtime:
 * in "sys" mode an error or an empty result is shown as such, there is NO fallback to sample data.
 */
export type DataSource = "demo" | "sys";

export const DATA_SOURCE: DataSource = import.meta.env.VITE_DATA_SOURCE === "sys" ? "sys" : "demo";
