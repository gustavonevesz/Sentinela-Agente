const assert = require('node:assert/strict')
const { readFileSync } = require('node:fs')
const { chromium } = require(process.env.SENTINELA_BROWSER_MODULE)

async function run() {
  const { origin, login, password, assets, ipam, operations, energy, reports } = JSON.parse(readFileSync(0, 'utf8'))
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
    if (reports) await verifyReports(page)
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

async function verifyReports(page) {
  await page.getByRole('button', { name: 'Relatórios', exact: true }).click()
  await page.getByRole('heading', { name: 'Relatórios e BI', exact: true }).waitFor()
  await page.getByRole('button', { name: 'Gerar relatório', exact: true }).click()
  await page.getByRole('button', { name: 'Pré-visualizar', exact: true }).click()
  await page.getByRole('region', { name: 'Conteúdo do relatório' }).getByRole('heading', { name: 'Relatório executivo' }).waitFor()
  await page.getByRole('heading', { name: 'Evolução de conflitos abertos' }).waitFor()
  await page.getByRole('combobox', { name: /Ação/ }).selectOption('generate')
  await page.getByRole('button', { name: 'Gerar arquivos', exact: true }).click()
  const [pdf] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('link', { name: 'PDF', exact: true }).click(),
  ])
  assert.match(pdf.suggestedFilename(), /^sentinela-[a-f0-9]{32}\.pdf$/)
  assert.equal(await pdf.failure(), null)
  await page.getByRole('button', { name: 'Envios automáticos', exact: true }).click()
  assert.equal(await page.getByLabel('Dia do mês', { exact: true }).inputValue(), '5')
  assert.equal(await page.getByLabel('Horário em São Paulo', { exact: true }).inputValue(), '08:00')
  await page.getByRole('combobox', { name: /Ação/ }).selectOption('preview')
  await page.getByRole('button', { name: 'Pré-visualizar envio', exact: true }).click()
  await page.getByRole('region', { name: 'Conteúdo do relatório' }).getByRole('heading', { name: 'Relatório executivo' }).waitFor()
  await page.getByRole('button', { name: 'Histórico de envios', exact: true }).click()
  await page.getByText('Nenhum envio registrado.', { exact: true }).waitFor()
  console.log('PASS reports browser preview, PDF download, monthly defaults and delivery history')
}

run().catch(error => {
  console.error(error.message)
  process.exitCode = 1
})
