const assert = require('node:assert/strict')
const { readFileSync } = require('node:fs')
const { chromium } = require(process.env.SENTINELA_BROWSER_MODULE)

async function run() {
  const { origin, login, password, assets } = JSON.parse(readFileSync(0, 'utf8'))
  const browser = await chromium.launch({ channel: 'msedge', headless: true })
  try {
    const page = await browser.newPage()
    page.setDefaultTimeout(8000)
    await page.goto(origin)
    await page.getByRole('heading', { name: 'Acesse sua conta' }).waitFor()
    await page.getByRole('button', { name: 'Esqueci minha senha' }).click()
    await page.getByRole('heading', { name: 'Recuperar acesso' }).waitFor()
    await page.getByRole('button', { name: 'Voltar ao login' }).click()
    await page.getByLabel('Login', { exact: true }).fill(login)
    await page.getByLabel('Senha', { exact: true }).fill(password)
    await page.getByRole('button', { name: 'Mostrar senha' }).click()
    assert.equal(await page.getByLabel('Senha', { exact: true }).getAttribute('type'), 'text')
    await page.getByRole('button', { name: 'Ocultar senha' }).click()
    await page.getByRole('button', { name: 'Entrar' }).click()
    await page.getByRole('heading', { name: 'Patrimônios e inventário' }).waitFor()
    if (assets) await verifyAssetDashboard(page)
    await page.getByRole('button', { name: 'Estado do sistema' }).click()
    await page.getByRole('heading', { name: 'Estado do sistema' }).waitFor()
    await page.getByRole('button', { name: 'Usuários e permissões' }).click()
    await page.getByRole('button', { name: `Editar ${login}` }).waitFor()
    await page.getByRole('button', { name: 'Administrador de teste' }).click()
    await page.getByRole('heading', { name: 'Meu perfil' }).waitFor()
    await page.getByText('Sessão atual', { exact: true }).waitFor()
    await page.getByRole('button', { name: 'Sair' }).click()
    await page.getByRole('heading', { name: 'Acesse sua conta' }).waitFor()
    console.log('PASS identity browser login, profile, directory and sign-out')
  } finally {
    await browser.close()
  }
}

async function verifyAssetDashboard(page) {
  await page.getByText('Gerenciar setores', { exact: true }).click()
  await page.getByLabel('Nome do setor', { exact: true }).fill('Setor visual')
  await page.getByRole('button', { name: 'Criar setor' }).click()
  await page.getByRole('button', { name: 'Setor visual', exact: true }).waitFor()
  await page.locator('summary').filter({ hasText: /^Cadastrar patrimônio$/ }).click()
  await page.getByLabel('Patrimônio', { exact: true }).fill('PC900001')
  await page.getByLabel('Setor inicial', { exact: true }).selectOption({ label: 'Setor visual' })
  await page.locator('button').filter({ hasText: /^Cadastrar patrimônio$/ }).click()
  const drawer = page.getByRole('dialog')
  await drawer.getByRole('heading', { name: 'PC900001' }).waitFor()
  await drawer.getByText('Ainda sem monitoramento', { exact: true }).waitFor()
  await page.keyboard.press('Escape')
  await drawer.waitFor({ state: 'hidden' })
  const filter = page.getByRole('button', { name: 'Setor visual', exact: true })
  await filter.click()
  assert.equal(await filter.getAttribute('aria-pressed'), 'true')
  await page.getByRole('button', { name: 'PC900001' }).waitFor()
  assert.ok(new URL(page.url()).searchParams.has('sector'))
  console.log('PASS assets browser registration, sector filter and detail drawer')
}

run().catch(error => {
  console.error(error.message)
  process.exitCode = 1
})
