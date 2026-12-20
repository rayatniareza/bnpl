import { mount } from '@ry/shell'
import { Merchant } from './Merchant'
import './style.css'

mount(<Merchant />, import.meta.env.VITE_API_URL)
