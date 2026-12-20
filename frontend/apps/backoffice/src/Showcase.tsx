import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { HelpCircle } from 'lucide-react'
import {
  Alert,
  Badge,
  Button,
  Card,
  Checkbox,
  DateDisplay,
  Dialog,
  Drawer,
  DropdownMenu,
  EmptyState,
  ErrorState,
  IconButton,
  Input,
  MoneyDisplay,
  RadioGroup,
  Select,
  Skeleton,
  Spinner,
  StatusIndicator,
  Switch,
  Table,
  Tabs,
  Textarea,
  Toast,
  Tooltip,
} from '@ry/ui'
export default function Showcase() {
  const [visible, show] = useState(false)
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<{ name: string }>()
  const notify = () => show(true)
  return (
    <>
      <Card className="stack">
        <h2>کنترل‌ها</h2>
        <div className="row">
          <Button onClick={notify}>نمایش پیام</Button>
          <Button disabled>غیرفعال (نمونه)</Button>
          <Dialog trigger={<Button variant="outline">گفت‌وگو</Button>} title="نمونه گفت‌وگو">
            برای بستن کلید گریز را بزنید.
          </Dialog>
          <Drawer title="نمونه منو" trigger={<Button variant="ghost">منوی جانبی</Button>}>
            محتوای نمونه
          </Drawer>
          <DropdownMenu
            trigger={<Button variant="outline">گزینه‌ها</Button>}
            items={[{ label: 'اعلان نمونه', action: notify }]}
          />
          <Tooltip label="نمایش راهنما">
            <IconButton label="راهنما" onClick={notify}>
              <HelpCircle />
            </IconButton>
          </Tooltip>
        </div>
        <form className="stack" onSubmit={handleSubmit(notify)}>
          <Input
            label="نام نمونه"
            {...register('name', { required: 'نام الزامی است' })}
            error={errors.name?.message}
          />
          <Textarea label="شرح" />
          <Select label="انتخاب">
            <option>اول</option>
            <option>دوم</option>
          </Select>
          <Checkbox label="تأیید" />
          <RadioGroup label="اندازه" options={['کوچک', 'بزرگ']} />
          <Switch label="اعلان" />
          <Button type="submit">بررسی فرم نمونه</Button>
        </form>
      </Card>
      <Card className="stack">
        <h2>وضعیت‌ها</h2>
        <div className="row">
          <Badge tone="success">نمونه موفق</Badge>
          <StatusIndicator tone="warning">در انتظار</StatusIndicator>
          <Spinner />
        </div>
        <Skeleton />
        <Alert>هشدار نمونه</Alert>
        <Tabs
          label="حالت‌ها"
          items={{
            خالی: <EmptyState title="فهرست خالی">نمونه بدون داده</EmptyState>,
            خطا: <ErrorState message="خطای نمونه" retry={notify} />,
          }}
        />
        <Table
          caption="نمونه قالب‌بندی"
          headers={['تاریخ', 'مبلغ نمونه']}
          rows={[
            [
              <DateDisplay value={new Date()} />,
              <MoneyDisplay value={{ currency: 'IRR', amountRial: '12345' }} />,
            ],
          ]}
        />
      </Card>
      <Toast open={visible} onOpenChange={show}>
        پیام نمونه
      </Toast>
    </>
  )
}
