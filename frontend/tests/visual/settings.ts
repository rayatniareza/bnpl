export const widths = [320, 390, 768, 1440] as const
export const previewPorts = { customer: 4811, backoffice: 4812, merchant: 4813, gateway: 4814 }
export type App = keyof typeof previewPorts
export const previewOrigin = (app: App) => `http://127.0.0.1:${previewPorts[app]}`

// No process listens here for the suite: all API responses are supplied by browser routes.
export const apiOrigin = 'http://127.0.0.1:4899'
