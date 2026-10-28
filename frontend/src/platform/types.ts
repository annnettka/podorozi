export interface Platform {
  kind: 'telegram' | 'browser';
  initData: string;
  previewName?: string;
  prepareAuthentication?(): Promise<void>;
  close?(): void;
  initialize(): () => void;
  setBackHandler(handler: (() => void) | null): () => void;
}
