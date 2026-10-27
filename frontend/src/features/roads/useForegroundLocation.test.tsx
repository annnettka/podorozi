// @vitest-environment jsdom
import { afterEach,beforeEach,expect,it,vi } from 'vitest';
import { act,renderHook,waitFor } from '@testing-library/react';
import { useForegroundLocation } from './useForegroundLocation';
import { api } from '../../services/api';
let success:PositionCallback;let failure:PositionErrorCallback|undefined;
const watch=vi.fn((ok:PositionCallback,fail?:PositionErrorCallback)=>{success=ok;failure=fail;return 17;});const clear=vi.fn();
beforeEach(()=>{Object.defineProperty(window,'isSecureContext',{configurable:true,value:true});Object.defineProperty(navigator,'onLine',{configurable:true,value:true});Object.defineProperty(document,'hidden',{configurable:true,value:false});Object.defineProperty(navigator,'geolocation',{configurable:true,value:{watchPosition:watch,clearWatch:clear}});vi.spyOn(api,'shareTripLocation').mockResolvedValue(undefined);vi.spyOn(api,'updateTripPosition').mockResolvedValue(undefined);});
afterEach(()=>{vi.restoreAllMocks();watch.mockClear();clear.mockClear();});
it('does not start automatically and stops on hiding without auto-resuming',async()=>{
 const q=renderHook(()=>useForegroundLocation('trip',true));expect(watch).not.toHaveBeenCalled();await act(()=>q.result.current.start());expect(watch).toHaveBeenCalledOnce();
 await act(async()=>success({coords:{latitude:49.84,longitude:24.03,accuracy:10},timestamp:Date.now()} as GeolocationPosition));await waitFor(()=>expect(api.updateTripPosition).toHaveBeenCalledOnce());
 await act(async()=>{Object.defineProperty(document,'hidden',{configurable:true,value:true});document.dispatchEvent(new Event('visibilitychange'));});expect(clear).toHaveBeenCalledWith(17);expect(api.shareTripLocation).toHaveBeenLastCalledWith('trip',false);expect(q.result.current.running).toBe(false);
 await act(async()=>{Object.defineProperty(document,'hidden',{configurable:true,value:false});document.dispatchEvent(new Event('visibilitychange'));});expect(watch).toHaveBeenCalledOnce();q.unmount();
});
it('handles permission denial and requires a new foreground action after offline',async()=>{
 const q=renderHook(()=>useForegroundLocation('trip',true));await act(()=>q.result.current.start());await act(async()=>failure?.({code:1} as GeolocationPositionError));expect(q.result.current.notice).toContain('Дозвіл');expect(q.result.current.running).toBe(false);
 await act(()=>q.result.current.start());await act(async()=>{Object.defineProperty(navigator,'onLine',{configurable:true,value:false});window.dispatchEvent(new Event('offline'));});expect(q.result.current.running).toBe(false);expect(api.shareTripLocation).toHaveBeenLastCalledWith('trip',false);q.unmount();
});
it('never begins watching after an in-flight sharing request resolves after unmount',async()=>{
 let resolve!:()=>void;vi.mocked(api.shareTripLocation).mockImplementation((_id,enabled)=>enabled?new Promise<void>(r=>{resolve=r;}):Promise.resolve());
 const q=renderHook(()=>useForegroundLocation('trip',true));let pending!:Promise<void>;act(()=>{pending=q.result.current.start();});q.unmount();await act(async()=>{resolve();await pending;});expect(watch).not.toHaveBeenCalled();expect(api.shareTripLocation).toHaveBeenLastCalledWith('trip',false);
});
it('stops on a hidden callback even if the platform omitted its visibility event',async()=>{
 const q=renderHook(()=>useForegroundLocation('trip',true));await act(()=>q.result.current.start());
 Object.defineProperty(document,'hidden',{configurable:true,value:true});
 await act(async()=>success({coords:{latitude:49.84,longitude:24.03,accuracy:10},timestamp:Date.now()} as GeolocationPosition));
 expect(clear).toHaveBeenCalledWith(17);expect(api.updateTripPosition).not.toHaveBeenCalled();expect(q.result.current.running).toBe(false);q.unmount();
});
it('rejects insecure or unsupported geolocation without sending consent',async()=>{
 Object.defineProperty(window,'isSecureContext',{configurable:true,value:false});const q=renderHook(()=>useForegroundLocation('trip',true));await act(()=>q.result.current.start());expect(api.shareTripLocation).not.toHaveBeenCalled();expect(watch).not.toHaveBeenCalled();expect(q.result.current.notice).toContain('HTTPS');q.unmount();
});
