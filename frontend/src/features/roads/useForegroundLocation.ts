import { useCallback, useEffect, useRef, useState } from 'react';
import { api, ApiError } from '../../services/api';
export function useForegroundLocation(trip: string, inProgress: boolean) {
  const [running,setRunning]=useState(false);const [starting,setStarting]=useState(false);const [notice,setNotice]=useState('');const watch=useRef<number|null>(null);const enabled=useRef(false);const last=useRef(0);const sending=useRef(false);const generation=useRef(0);
  const clear=useCallback(()=>{enabled.current=false;generation.current++;if(watch.current!=null){navigator.geolocation?.clearWatch(watch.current);watch.current=null;}setRunning(false);},[]);
  const pause=useCallback(async()=>{clear();try{await api.shareTripLocation(trip,false);setNotice('Передавання позиції призупинено.');}catch{setNotice('На цьому пристрої передавання зупинено. Без мережі сервер видалить останню позицію після короткого строку зберігання.');}},[trip,clear]);
  const start=async()=>{
    const requestGeneration=++generation.current;
    setNotice('');if(!inProgress){setNotice('Спочатку розпочніть поїздку.');return;}
    if(!window.isSecureContext || !navigator.geolocation){setNotice('Для геолокації потрібен HTTPS і підтримка браузера.');return;}
    if(document.hidden || !navigator.onLine){setNotice('Відкрийте застосунок і перевірте мережу.');return;}
    setStarting(true);
    try{await api.shareTripLocation(trip,true);}catch(e){setStarting(false);setNotice(e instanceof Error?e.message:'Не вдалося ввімкнути передавання.');return;}
    setStarting(false);
    if(requestGeneration!==generation.current || document.hidden) {void api.shareTripLocation(trip,false).catch(()=>{});return;}
    clear();enabled.current=true;const current=++generation.current;setRunning(true);last.current=0;
    try { watch.current=navigator.geolocation.watchPosition(position=>{
      if(!enabled.current || current!==generation.current)return;
      if(document.hidden || !navigator.onLine){void pause();return;}
      if(sending.current || Date.now()-last.current<10_000)return;
      if(position.coords.accuracy>80){setNotice('GPS неточний. Очікуємо точність до 80 м; попередня позиція може застаріти.');return;}
      sending.current=true;last.current=Date.now();
      void api.updateTripPosition(trip,{latitude:position.coords.latitude,longitude:position.coords.longitude},position.coords.accuracy,new Date(position.timestamp).toISOString())
        .then(()=>{if(current===generation.current)setNotice('Позицію оновлено. Передавання працює лише поки застосунок відкритий.');})
        .catch(e=>{if(current!==generation.current)return;setNotice(e instanceof Error?e.message:'Позицію не передано.');if(e instanceof ApiError && [401,403,409,410].includes(e.status)){clear();}else if(!navigator.onLine || (e instanceof ApiError && e.status===0)){void pause();}})
        .finally(()=>{sending.current=false;});
    },error=>{if(current!==generation.current)return;clear();void api.shareTripLocation(trip,false).catch(()=>{});setNotice(error.code===1?'Дозвіл на GPS не надано. Передавання вимкнено.':'GPS недоступний або час очікування минув. Передавання призупинено.');},{enableHighAccuracy:true,maximumAge:10_000,timeout:15_000}); }
    catch { clear();void api.shareTripLocation(trip,false).catch(()=>{});setNotice('Браузер не дозволив запуск GPS. Передавання вимкнено.'); }
  };
  useEffect(()=>{const hidden=()=>{if(document.hidden && enabled.current)void pause();};const offline=()=>{if(enabled.current)void pause();};document.addEventListener('visibilitychange',hidden);window.addEventListener('offline',offline);return()=>{document.removeEventListener('visibilitychange',hidden);window.removeEventListener('offline',offline);const wasEnabled=enabled.current;clear();if(wasEnabled)void api.shareTripLocation(trip,false).catch(()=>{});};},[trip,clear,pause]);
  useEffect(()=>{if(!inProgress && enabled.current)void pause();},[inProgress,pause]);
  return {running,starting,notice,start,pause,stop:async()=>{await pause();setNotice('Передавання позиції зупинено. Новий запуск потребує вашої дії.');}};
}
