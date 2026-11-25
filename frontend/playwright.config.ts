import { defineConfig } from '@playwright/test'
export default defineConfig({
  testDir:'./tests',timeout:50000,workers:1,reporter:'list',
  use:{baseURL:process.env.UTAIA_TEST_URL??'http://127.0.0.1:5188',browserName:'chromium',
    viewport:{width:1440,height:900},trace:'retain-on-failure'},
})
