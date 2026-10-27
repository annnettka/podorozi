// @vitest-environment jsdom
import {afterEach,beforeEach,expect,it,vi} from 'vitest';
import {cleanup,render,screen} from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import {MemoryRouter} from 'react-router-dom';
import {QueryClient,QueryClientProvider} from '@tanstack/react-query';
import {api} from '../../services/api';
import {LiveTripScreen} from './LiveTripScreen';
import type {ActiveTrip,RoadPlan} from '../../shared/roadTypes';
import type {Trip} from '../../shared/types';
const auth=vi.hoisted(()=>({user:{id:'driver',displayName:'Водій'},loading:false}));
const tracking=vi.hoisted(()=>({running:false,starting:false,notice:'',start:vi.fn(),pause:vi.fn(),stop:vi.fn()}));
vi.mock('../auth/AuthProvider',()=>({useAuth:()=>auth}));
vi.mock('./useForegroundLocation',()=>({useForegroundLocation:()=>tracking}));
vi.mock('../locations/RouteMap',()=>({default:({livePoint}:{livePoint?:unknown})=><div data-testid="live-map">{livePoint?'precise-position':'no-precise-position'}</div>}));
const trip:Trip={id:'trip',from:{id:'a',name:'Центр',area:'Львів'},to:{id:'b',name:'Сихів',area:'Львів'},departureAt:'2026-10-27T10:00:00Z',seats:2,pricePerSeat:0,notes:null,status:'InProgress',driver:{id:'driver',displayName:'Водій',photoUrl:null},vehicle:null};
const state:ActiveTrip={status:'InProgress',isDriver:true,sharingEnabled:false,stale:true,position:null,approximateProgressPercent:null,availableSeats:2,pickups:[],canRequestSeat:false,startedAt:'2026-10-27T10:00:00Z',notice:'Геолокація лише у відкритому застосунку.',navigationStops:[]};
const plan:RoadPlan={id:'plan',provider:'OSRM',geometry:{type:'LineString',coordinates:[[24.03,49.84],[24.06,49.8]]},waypoints:[],distanceMeters:5000,durationSeconds:600,maxDetourMinutes:5,expiresAt:null};
function setup(){render(<QueryClientProvider client={new QueryClient({defaultOptions:{queries:{retry:false},mutations:{retry:false}}})}><MemoryRouter><LiveTripScreen trip={trip}/></MemoryRouter></QueryClientProvider>);}
beforeEach(()=>{auth.user.id='driver';vi.spyOn(api,'activeTrip').mockResolvedValue(state);vi.spyOn(api,'tripRoute').mockResolvedValue(plan);tracking.start.mockResolvedValue(undefined);tracking.pause.mockResolvedValue(undefined);tracking.stop.mockResolvedValue(undefined);});
afterEach(()=>{cleanup();vi.restoreAllMocks();tracking.start.mockClear();tracking.pause.mockClear();tracking.stop.mockClear();});
it('does not start GPS without explicit per-trip consent or send end-trip actions before confirmation',async()=>{
 const end=vi.spyOn(api,'tripState');setup();const user=userEvent.setup();const start=await screen.findByRole('button',{name:'Ділитися позицією'});await user.click(start);expect(tracking.start).not.toHaveBeenCalled();
 await user.click(screen.getByRole('checkbox',{name:/Дозволяю показувати точну позицію/}));await user.click(start);expect(tracking.start).toHaveBeenCalledOnce();
 await user.click(screen.getByRole('button',{name:'Завершити поїздку'}));expect(end).not.toHaveBeenCalled();expect(screen.getByRole('button',{name:'Підтвердити'})).toBeTruthy();
});
it('does not fabricate zero progress or a live point when route progress is unknown',async()=>{
 auth.user.id='outsider';vi.mocked(api.activeTrip).mockResolvedValue({...state,isDriver:false,stale:false});setup();
 expect(await screen.findByText('Прогрес маршрутом зараз не визначено')).toBeTruthy();expect(screen.queryByText(/Орієнтовний прогрес: 0%/)).toBeNull();expect(screen.getByTestId('live-map').textContent).toBe('no-precise-position');expect(screen.queryByRole('button',{name:'Хочу з вами'})).toBeNull();expect(tracking.start).not.toHaveBeenCalled();
});
