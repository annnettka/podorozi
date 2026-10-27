export interface Platform {
  kind: 'telegram' | 'browser';
  initData: string;
  previewName?: string;
  close?(): void;
  initialize(): () => void;
  setBackHandler(handler: (() => void) | null): () => void;
}
