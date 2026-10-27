// @vitest-environment jsdom
import { afterEach,beforeEach,expect,it,vi } from 'vitest';
import { render,screen,cleanup,waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient,QueryClientProvider } from '@tanstack/react-query';
import { api } from '../../services/api';
import { RoadRoutePlanner } from './RoadRoutePlanner';
const a={id:'a',name:'Центр',area:'Львів',latitude:49.84,longitude:24.03};const b={id:'b',name:'Сихів',area:'Львів',latitude:49.8,longitude:24.06};
const via1={id:'v1',name:'Наукова',area:'Львів',latitude:49.82,longitude:24.02};const via2={id:'v2',name:'Вокзал',area:'Львів',latitude:49.83,longitude:24.01};
vi.mock('../locations/RouteMap',()=>({default:({geometry}:{geometry?:unknown})=><div data-testid="road-map">{geometry?'road-geometry':'points-only'}</div>}));
const plan={id:'road-1',provider:'OSRM',geometry:{type:'LineString' as const,coordinates:[[24.03,49.84],[24.02,49.82],[24.06,49.8]] as [number,number][]},waypoints:[],distanceMeters:7000,durationSeconds:900,maxDetourMinutes:5,expiresAt:'2026-10-28T10:00:00Z'};
beforeEach(()=>{vi.spyOn(api,'locations').mockResolvedValue([a,b,via1,via2]);vi.spyOn(api,'routingCapabilities').mockResolvedValue({configured:true,provider:'OSRM',avoidPolygons:false,maxWaypoints:10});});
afterEach(()=>{cleanup();vi.restoreAllMocks();});
function setup(){const select=vi.fn();render(<QueryClientProvider client={new QueryClient({defaultOptions:{queries:{retry:false}}})}><RoadRoutePlanner from={a} to={b} onSelect={select}/></QueryClientProvider>);return select;}
it('keeps waypoint order through edits and requires explicit alternative selection',async()=>{
 const calculate=vi.spyOn(api,'calculateRoadRoute').mockResolvedValue([plan,{...plan,id:'road-2'}]);const select=setup();const user=userEvent.setup();
 await user.click(await screen.findByRole('button',{name:'Додати проміжну точку'}));await user.selectOptions(screen.getByLabelText('Місце точки 1'),'v1');
 await user.click(screen.getByRole('button',{name:'Додати проміжну точку'}));await user.selectOptions(screen.getByLabelText('Місце точки 2'),'v2');await user.click(screen.getByRole('button',{name:'Підняти точку 2'}));
 await user.click(screen.getByRole('button',{name:'Розрахувати маршрут'}));await screen.findByText(/Варіант 1/);
 expect(calculate).toHaveBeenCalledWith([{label:a.name,point:{latitude:a.latitude,longitude:a.longitude}},{label:via2.name,point:{latitude:via2.latitude,longitude:via2.longitude}},{label:via1.name,point:{latitude:via1.latitude,longitude:via1.longitude}},{label:b.name,point:{latitude:b.latitude,longitude:b.longitude}}],5);
 expect(select).not.toHaveBeenCalledWith(plan);await user.click(screen.getAllByRole('radio')[0]);expect(select).toHaveBeenLastCalledWith(plan);expect(screen.getByTestId('road-map').textContent).toBe('road-geometry');
 await user.clear(screen.getByLabelText('Назва точки 1'));await waitFor(()=>expect(select).toHaveBeenLastCalledWith(null));expect(screen.queryAllByRole('radio')).toHaveLength(0);
});
it('shows provider failure without fabricated road geometry or a selected plan',async()=>{
 vi.spyOn(api,'calculateRoadRoute').mockRejectedValue(new Error('Маршрутизатор недоступний'));const select=setup();await userEvent.click(await screen.findByRole('button',{name:'Розрахувати маршрут'}));
 expect(await screen.findByRole('alert')).toHaveProperty('textContent','Маршрутизатор недоступний');expect(screen.getByTestId('road-map').textContent).toBe('points-only');expect(select).toHaveBeenLastCalledWith(null);
});
