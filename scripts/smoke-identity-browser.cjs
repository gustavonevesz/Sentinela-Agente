const assert = require('node:assert/strict')
const { readFileSync } = require('node:fs')
const { chromium } = require(process.env.SENTINELA_BROWSER_MODULE)

async function run() {
  const { origin, login, password } = JSON.parse(readFileSync(0, 'utf8'))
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

run().catch(error => {
  console.error(error.message)
  process.exitCode = 1
})
