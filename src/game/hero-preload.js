import { CLASS_ORDER } from "../data/classes.js";
import { ensureModels, keysForHero, modelReady } from "./models.js";

// Share one bounded loading job between the title and character selection screens.
export function createHeroPreloader(ids, load, ready, concurrency = 2) {
  let job = null, complete = false, done = 0;
  const listeners = new Set();
  const notify = () => { for (const fn of listeners) fn(done, ids.length); };
  return {
    get ready() { return complete; },
    start(progress) {
      if (complete) { progress?.(ids.length, ids.length); return Promise.resolve({ missing: [] }); }
      if (progress) { listeners.add(progress); progress(done, ids.length); }
      if (job) return job;
      done = 0;
      let next = 0;
      const missing = [];
      const worker = async () => {
        while (next < ids.length) {
          const id = ids[next++];
          try { await load(id); if (!ready(id)) missing.push(id); }
          catch { missing.push(id); }
          done++; notify();
        }
      };
      job = Promise.all(Array.from({ length: Math.max(1, Math.min(concurrency, ids.length)) }, worker))
        .then(() => { complete = missing.length === 0; return { missing }; })
        .finally(() => { job = null; listeners.clear(); });
      return job;
    },
  };
}

export const heroPreload = createHeroPreloader(CLASS_ORDER,
  id => ensureModels(keysForHero(id)), id => modelReady(`player_${id}`));
