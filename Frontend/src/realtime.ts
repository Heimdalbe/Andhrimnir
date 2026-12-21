import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useEffect } from 'react'

export function useUpdates(path: string, event: string, refresh: () => void) {
  useEffect(() => {
    const hub = new HubConnectionBuilder().withUrl(path).withAutomaticReconnect().configureLogging(LogLevel.Error).build()
    let active = true
    let retry: ReturnType<typeof setTimeout> | undefined
    async function connect() {
      try {
        await hub.start()
        if (active) refresh()
      } catch {
        if (active) retry = setTimeout(() => void connect(), 3000)
      }
    }
    hub.on(event, refresh)
    hub.onreconnected(refresh)
    hub.onclose(() => {
      if (active) retry = setTimeout(() => void connect(), 3000)
    })
    void connect()
    return () => {
      active = false
      clearTimeout(retry)
      void hub.stop()
    }
  }, [path, event, refresh])
}
