import { crc32, inflateRawSync } from 'node:zlib'

export const employeeColumns = [
  'employee_number',
  'first_name',
  'last_name',
  'mobile',
  'national_id',
  'department',
  'position',
  'program_code',
  'configured_ceiling_rial',
  'employment_start_date',
] as const

// Test-only adapter for the small workbook returned by our development template endpoint.
// Preserve the server's workbook and header; replace only the employee sheet's data rows.
export function fillEmployeeTemplate(template: Buffer, rows: readonly (readonly string[])[]) {
  const entries = new Map<string, Buffer>()
  const end = template.lastIndexOf(Buffer.from([0x50, 0x4b, 0x05, 0x06]))
  if (end < 0) throw new Error('The employee template is not XLSX')
  let cursor = template.readUInt32LE(end + 16)
  for (let count = 0; count < template.readUInt16LE(end + 10); count++) {
    if (template.readUInt32LE(cursor) !== 0x02014b50) throw new Error('Invalid XLSX directory')
    const nameLength = template.readUInt16LE(cursor + 28)
    const dataLength = template.readUInt32LE(cursor + 20)
    const offset = template.readUInt32LE(cursor + 42)
    const name = template.toString('utf8', cursor + 46, cursor + 46 + nameLength)
    const start =
      offset + 30 + template.readUInt16LE(offset + 26) + template.readUInt16LE(offset + 28)
    const data = template.subarray(start, start + dataLength)
    const method = template.readUInt16LE(cursor + 10)
    if (method !== 0 && method !== 8) throw new Error('Unsupported template compression')
    entries.set(name, method === 8 ? inflateRawSync(data, { maxOutputLength: 1024 * 1024 }) : data)
    cursor +=
      46 + nameLength + template.readUInt16LE(cursor + 30) + template.readUInt16LE(cursor + 32)
  }

  const sheet = [...entries].find(
    ([name, data]) =>
      /^xl\/worksheets\/[^/]+\.xml$/.test(name) &&
      employeeColumns.every((column) => data.includes(column)),
  )
  if (!sheet) throw new Error('Missing employee header in template worksheet')
  const [name, data] = sheet
  const escape = (text: string) =>
    text.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
  const xml = data.toString('utf8')
  const endOfHeader = xml.match(/<\/((?:[\w]+:)?row)>/)
  if (!endOfHeader || endOfHeader.index === undefined)
    throw new Error('Missing employee header row')
  const namespace = endOfHeader[1]!.slice(0, -3)
  const start = endOfHeader.index + endOfHeader[0].length
  const endOfData = xml.indexOf(`</${namespace}sheetData>`, start)
  if (endOfData < 0) throw new Error('Missing employee sheet data')
  const contents = rows
    .map((row, i) => {
      if (row.length !== employeeColumns.length) throw new Error('Wrong employee row width')
      const n = i + 2
      const cells = row.map(
        (value, j) =>
          `<${namespace}c r="${String.fromCharCode(65 + j)}${n}" t="inlineStr"><${namespace}is><${namespace}t>${escape(value)}</${namespace}t></${namespace}is></${namespace}c>`,
      )
      return `<${namespace}row r="${n}">${cells.join('')}</${namespace}row>`
    })
    .join('')
  entries.set(name, Buffer.from(xml.slice(0, start) + contents + xml.slice(endOfData)))
  return {
    name: 'synthetic-employees.xlsx',
    mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
    buffer: zip(entries),
  }
}

function zip(entries: Map<string, Buffer>) {
  const files: Buffer[] = []
  const directory: Buffer[] = []
  let offset = 0
  for (const [name, body] of entries) {
    const path = Buffer.from(name)
    const local = Buffer.alloc(30)
    local.writeUInt32LE(0x04034b50, 0)
    local.writeUInt16LE(20, 4)
    local.writeUInt32LE(crc32(body), 14)
    local.writeUInt32LE(body.length, 18)
    local.writeUInt32LE(body.length, 22)
    local.writeUInt16LE(path.length, 26)
    const central = Buffer.alloc(46)
    central.writeUInt32LE(0x02014b50, 0)
    central.writeUInt16LE(20, 4)
    local.copy(central, 6, 4, 30)
    central.writeUInt32LE(offset, 42)
    files.push(local, path, body)
    directory.push(central, path)
    offset += local.length + path.length + body.length
  }
  const footer = Buffer.alloc(22)
  footer.writeUInt32LE(0x06054b50, 0)
  footer.writeUInt16LE(entries.size, 8)
  footer.writeUInt16LE(entries.size, 10)
  footer.writeUInt32LE(
    directory.reduce((bytes, part) => bytes + part.length, 0),
    12,
  )
  footer.writeUInt32LE(offset, 16)
  return Buffer.concat([...files, ...directory, footer])
}
