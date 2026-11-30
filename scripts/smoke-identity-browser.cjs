const assert = require('node:assert/strict')
const { readFileSync } = require('node:fs')
const { chromium } = require(process.env.SENTINELA_BROWSER_MODULE)

async function run() {
  const { origin, login, password, assets, ipam, operations, energy } = JSON.parse(readFileSync(0, 'utf8'))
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
    if (assets) await verifyAssetDashboard(page, operations)
    if (ipam) await verifyIpam(page)
    if (energy) await verifyEnergy(page)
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

async function verifyAssetDashboard(page, operations) {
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
  if (operations) {
    await drawer.getByText('Operações controladas', { exact: true }).click()
    await drawer.getByText('Nenhuma operação registrada.', { exact: true }).waitFor()
    console.log('PASS operations browser history and empty state')
  }
  await page.keyboard.press('Escape')
  await drawer.waitFor({ state: 'hidden' })
  const filter = page.getByRole('button', { name: 'Setor visual', exact: true })
  await filter.click()
  assert.equal(await filter.getAttribute('aria-pressed'), 'true')
  await page.getByRole('button', { name: 'PC900001' }).waitFor()
  assert.ok(new URL(page.url()).searchParams.has('sector'))
  console.log('PASS assets browser registration, sector filter and detail drawer')
}

async function verifyIpam(page) {
  await page.getByRole('button', { name: 'Mapa de IPs', exact: true }).click()
  await page.getByRole('heading', { name: 'Mapa de IPs', exact: true }).waitFor()
  await page.getByText('Cadastrar contexto de rede', { exact: true }).click()
  await page.getByLabel('Nome do contexto', { exact: true }).fill('Rede visual IPAM')
  await page.getByRole('button', { name: 'Criar contexto', exact: true }).click()
  await page.getByText('Cadastrar faixa', { exact: true }).click()
  await page.getByLabel('Sub-rede em CIDR', { exact: true }).fill('198.51.100.0/24')
  await page.getByLabel('Primeiro IP', { exact: true }).fill('198.51.100.1')
  await page.getByLabel('Último IP', { exact: true }).fill('198.51.100.3')
  await page.getByLabel('Categoria', { exact: true }).fill('Computadores')
  await page.getByRole('button', { name: 'Criar faixa', exact: true }).click()
  await page.getByRole('button', { name: '198.51.100.2 · Desconhecido', exact: true }).click()
  await page.getByText('Nenhuma evidência registrada.', { exact: true }).waitFor()
  await page.getByRole('button', { name: 'Conflitos', exact: true }).click()
  await page.getByRole('heading', { name: 'Central de conflitos', exact: true }).waitFor()
  await page.getByText('Nenhuma ocorrência para este filtro.', { exact: true }).waitFor()
  console.log('PASS IPAM browser context, range, IP grid and conflict center')
}

async function verifyEnergy(page) {
  await page.getByRole('button', { name: 'Energy', exact: true }).click()
  await page.getByRole('heading', { name: 'Sentinela Energy', exact: true }).waitFor()
  await page.getByText('Políticas e horários', { exact: true }).click()
  assert.equal(await page.getByLabel('Horário de referência', { exact: true }).inputValue(), '22:00')
  await page.getByRole('button', { name: 'Executar análise', exact: true }).click()
  await page.getByRole('region', { name: 'Resultados da análise' }).getByText('0 desligamentos executados').waitFor()
  console.log('PASS Energy browser 22h reference, simulation and results')
}

run().catch(error => {
  console.error(error.message)
  process.exitCode = 1
})
