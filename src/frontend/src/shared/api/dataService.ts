import type { Dataset } from "../types";
import { generateDataset } from "../mock-data/generate";
import { todayVN } from "../utils/date";

/**
 * Service boundary. Pages depend only on this interface (through DataProvider).
 * Later, implement it with an HttpDataService that calls the app backend (never SYS directly).
 * Read-only by design: there are intentionally no write methods.
 */
export interface DataService {
  readonly sourceName: string;
  getDataset(): Promise<Dataset>;
}

export class MockDataService implements DataService {
  readonly sourceName = "MockDataService (SAMPLE DATA)";
  private cache: Dataset | null = null;
  async getDataset(): Promise<Dataset> {
    this.cache ??= generateDataset(todayVN());
    return this.cache;
  }
}

export const dataService: DataService = new MockDataService();
