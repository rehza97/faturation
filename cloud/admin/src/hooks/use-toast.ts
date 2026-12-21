import { useCallback } from 'react'
import { toast as sonnerToast } from 'sonner'

export function useToast() {
  const toast = useCallback(
    (options: {
      title?: string
      description?: string
      variant?: 'default' | 'destructive'
    }) => {
      if (options.variant === 'destructive') {
        sonnerToast.error(options.title, { description: options.description })
      } else {
        sonnerToast.success(options.title, { description: options.description })
      }
    },
    [],
  )
  return { toast }
}
