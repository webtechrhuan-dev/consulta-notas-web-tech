import { expect, test } from "@playwright/test";

test("login loads only authorized clients and submits a mocked consultation", async ({ page }) => {
  await page.route("**/api/auth/login", route => route.fulfill({
    status: 200, contentType: "application/json", body: JSON.stringify({ token: "fake-test-jwt", expiresInMinutes: 30 }),
  }));
  await page.route("**/api/clients", route => route.fulfill({
    status: 200, contentType: "application/json",
    body: JSON.stringify([{ id: "client-1", document: "11222333000181", legalName: "Cliente de Teste" }]),
  }));
  await page.route("**/api/nfe/consultar-chave", async route => {
    expect(route.request().headers()["authorization"]).toBe("Bearer fake-test-jwt");
    await route.fulfill({
      status: 200, contentType: "application/json",
      body: JSON.stringify({ ambiente: "homologation", chave: "1111...2222", cStat: "137", xMotivo: "Nenhum documento localizado", documentos: [] }),
    });
  });

  await page.goto("/");
  await page.getByLabel("E-mail").fill("teste@example.invalid");
  await page.getByLabel("Senha").fill("senha-ficticia");
  await page.getByRole("button", { name: /entrar/i }).click();
  await expect(page.getByLabel("Cliente autorizado")).toBeVisible();
  await expect(page.getByRole("option", { name: /Cliente de Teste/ })).toBeAttached();

  await page.getByLabel("Chave de acesso (44 dígitos)").fill("1".repeat(44));
  await page.getByLabel("Certificado digital A1 (.pfx ou .p12)").setInputFiles({
    name: "fake-test.pfx", mimeType: "application/x-pkcs12", buffer: Buffer.from("fixture-not-a-real-certificate"),
  });
  await page.getByLabel("Senha do certificado").fill("senha-ficticia");
  await page.getByRole("button", { name: /consultar na sefaz/i }).click();
  await expect(page.getByText("cStat 137")).toBeVisible();
  await expect(page.getByText("Nenhum documento localizado")).toBeVisible();
});

test("shows login error when API rejects credentials", async ({ page }) => {
  await page.route("**/api/auth/login", route => route.fulfill({
    status: 401, contentType: "application/problem+json", body: JSON.stringify({ title: "Unauthorized" }),
  }));
  await page.goto("/");
  await page.getByLabel("E-mail").fill("invalid@example.invalid");
  await page.getByLabel("Senha").fill("senha-ficticia");
  await page.getByRole("button", { name: /entrar/i }).click();
  await expect(page.getByRole("alert")).toContainText("Unauthorized");
});

test("does not submit consultation without an authorized client", async ({ page }) => {
  await page.route("**/api/auth/login", route => route.fulfill({
    status: 200, contentType: "application/json", body: JSON.stringify({ token: "fake-test-jwt" }),
  }));
  await page.route("**/api/clients", route => route.fulfill({
    status: 200, contentType: "application/json", body: "[]",
  }));
  await page.goto("/");
  await page.getByLabel("E-mail").fill("teste@example.invalid");
  await page.getByLabel("Senha").fill("senha-ficticia");
  await page.getByRole("button", { name: /entrar/i }).click();
  await expect(page.getByText("Nenhum cliente autorizado foi encontrado")).toBeVisible();
  await expect(page.getByRole("button", { name: /consultar na sefaz/i })).toBeDisabled();
});
