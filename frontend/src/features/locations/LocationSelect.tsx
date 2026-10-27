import { useQuery } from '@tanstack/react-query';
import type { ComponentPropsWithRef } from 'react';
import { api } from '../../services/api';

export function useLocations() {
  return useQuery({ queryKey: ['locations'], queryFn: ({ signal }) => api.locations(signal), staleTime: 60 * 60 * 1000 });
}
export function LocationSelect({ placeholder, ...props }: ComponentPropsWithRef<'select'> & { placeholder: string }) {
  const { data, isPending, isError } = useLocations();
  return <select {...props} disabled={props.disabled || isPending || isError}><option value="">{isPending ? 'Завантажуємо місця…' : isError ? 'Місця тимчасово недоступні' : placeholder}</option>
    {[['Львів', data?.filter(l => l.area === 'Львів')], ['Поруч зі Львовом', data?.filter(l => l.area !== 'Львів')]].map(([name, items]) => <optgroup key={name as string} label={name as string}>{(items as typeof data)?.map(location => <option key={location.id} value={location.id}>{location.name} · {location.area}</option>)}</optgroup>)}
  </select>;
}
