import { browserPlatform } from './browser';
import { telegramPlatform } from './telegram';
export const platform = telegramPlatform() ?? browserPlatform;
