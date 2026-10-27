export interface Platform {
  kind: 'telegram' | 'browser';
  initData: string;
  previewName?: string;
  initialize(): () => void;
  setBackHandler(handler: (() => void) | null): () => void;
}
