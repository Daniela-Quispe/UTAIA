import '@fontsource-variable/inter'
import './style.css'
import React from 'react'
import {createRoot} from 'react-dom/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BrowserRouter } from 'react-router-dom'
import { App } from './App'

const client=new QueryClient({defaultOptions:{queries:{retry:false,staleTime:15_000,refetchOnWindowFocus:false}}})
createRoot(document.getElementById('root')!).render(<React.StrictMode><QueryClientProvider client={client}><BrowserRouter><App/></BrowserRouter></QueryClientProvider></React.StrictMode>)
