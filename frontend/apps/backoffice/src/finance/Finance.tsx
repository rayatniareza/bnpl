import { useLocation } from 'react-router'
import { Editor, JournalDetail } from './Journal'
import { Accounts, Parties, Periods } from './Registers'
import { Dashboard, Integrity, Report } from './Reports'
import type { financePages } from './pages'
import './finance.css'

type Section = (typeof financePages)[number][0] | 'detail'
export default function Finance({ section }: { section: Section }) {
  const { search } = useLocation()
  return <section className="finance stack">{content(section, search)}</section>
}
function content(section: Section, search: string) {
  switch (section) {
    case '':
      return <Dashboard />
    case 'accounts':
      return <Accounts />
    case 'parties':
      return <Parties />
    case 'periods':
      return <Periods />
    case 'journals/new':
      return <Editor />
    case 'detail':
      return <JournalDetail />
    case 'integrity':
      return <Integrity />
    default:
      return <Report key={search} kind={section} />
  }
}
