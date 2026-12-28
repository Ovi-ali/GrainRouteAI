import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { AuthProvider } from '../auth/AuthContext'
import { Badge, ErrorState, SimulatedTag } from '../components/ui'
import { dateTime, hours, label, money, tons } from '../lib/format'
import LoginPage from '../pages/LoginPage'
import { validateShipment, type ShipmentForm } from '../pages/CreateShipmentPage'

const wrap = (ui: React.ReactNode) =>
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter><AuthProvider>{ui}</AuthProvider></MemoryRouter>
    </QueryClientProvider>,
  )

afterEach(() => vi.restoreAllMocks())

describe('formatting', () => {
  it('formats money, tons, hours and labels', () => {
    expect(money(195000)).toBe('$195,000')
    expect(tons(10000)).toBe('10,000 t')
    expect(hours(150)).toBe('6.3 days')
    expect(hours(12)).toBe('12 h')
    expect(label('RecoveryRequired')).toBe('Recovery Required')
    expect(dateTime('2026-12-20T08:00:00Z')).toBe('2026-12-20 08:00 UTC')
  })
})

describe('components', () => {
  it('renders status and severity badges', () => {
    render(<><Badge value="RecoveryRequired" /><Badge kind="severity" value="Critical" /></>)
    expect(screen.getByText('Recovery Required')).toBeInTheDocument()
    expect(screen.getByText('Critical')).toBeInTheDocument()
  })
  it('marks simulated data clearly', () => {
    render(<SimulatedTag />)
    expect(screen.getByText('Simulated')).toHaveAttribute('title', expect.stringContaining('not live'))
  })
  it('shows an error state with retry', async () => {
    const retry = vi.fn()
    render(<ErrorState error={new Error('API down')} onRetry={retry} />)
    expect(screen.getByRole('alert')).toHaveTextContent('API down')
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(retry).toHaveBeenCalled()
  })
})

describe('shipment form validation', () => {
  const valid: ShipmentForm = {
    customerId: 'c', commodityId: '1', quantityTons: '10000', originTerminalId: 'a', destinationTerminalId: 'b', mode: 'Barge',
    plannedDepartureAt: '2026-12-20T08:00', expectedArrivalAt: '2027-01-02T08:00', deliveryDeadline: '2027-01-03T17:00',
    commitment: 'Flexible', commitmentNotes: '', transportationCost: '195000', equipmentReference: '', status: 'Scheduled',
  }
  it('accepts a valid shipment', () => expect(validateShipment(valid)).toEqual({}))
  it('rejects bad quantity, same terminals and dates in the wrong order', () => {
    const e = validateShipment({ ...valid, quantityTons: '-1', destinationTerminalId: 'a', expectedArrivalAt: '2026-12-19T08:00' })
    expect(e.quantityTons).toBeTruthy()
    expect(e.destinationTerminalId).toBeTruthy()
    expect(e.expectedArrivalAt).toBeTruthy()
  })
})

describe('login page', () => {
  it('validates input before calling the API', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch')
    wrap(<LoginPage />)
    await userEvent.click(await screen.findByRole('button', { name: 'Sign in' }))
    expect(screen.getByRole('alert')).toHaveTextContent('valid email')
    expect(fetchSpy).not.toHaveBeenCalled()
  })
  it('shows the API error message on failed login', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify({ title: 'Email or password is incorrect.' }), { status: 401 }))
    wrap(<LoginPage />)
    await userEvent.type(await screen.findByLabelText('Email'), 'manager@demo.grainroute.local')
    await userEvent.type(screen.getByLabelText('Password'), 'wrong')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('incorrect')
  })
})
