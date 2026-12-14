// This test-only entry is copied into the pinned checkout, never into the
// upstream application bundle. It mounts actual upstream OptionsApiForm.
import React, { useState } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router-dom';
import { MantineProvider, Button, Stack } from '@mantine/core';
import { Notifications } from '@mantine/notifications';
import { I18nProvider } from '@lingui/react';
import { i18n } from '@lingui/core';
import { QueryClient } from '@tanstack/react-query';
import { api, setApiDefaults } from './src/App';
import { ApiProvider } from './src/contexts/ApiContext';
import { OptionsApiForm } from './src/components/forms/ApiForm';

const machine1 = '00000000-0000-4000-8000-000000000001';
const fields = { name: {}, description: {} };
const dependentFields = {
  // A synthetic text input for the captured machine IDs. The actual upstream
  // DependentField and nested choice rendering are not replaced.
  machine: { field_type: 'string' as const, label: 'Synthetic machine', value: machine1 },
  driver_options: {}
};
const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
function Probe() {
  const [form, setForm] = useState<'create' | 'edit' | 'dependent' | null>(null);
  return <Stack>
    <h1>P0 upstream form component probe</h1>
    <Button onClick={() => setForm('create')}>Probe create form</Button>
    <Button onClick={() => setForm('edit')}>Probe edit form</Button>
    <Button onClick={() => setForm('dependent')}>Probe dependent form</Button>
    {form === 'create' && <OptionsApiForm key="create" opened props={{
      url: '/api/part/', method: 'POST', fields
    }} />}
    {form === 'edit' && <OptionsApiForm key="edit" opened props={{
      url: '/api/part/1/', method: 'PATCH', fields, fetchInitialData: true
    }} />}
    {form === 'dependent' && <OptionsApiForm key="dependent" opened props={{
      url: '/api/label/print/', method: 'POST', fields: dependentFields
    }} />}
  </Stack>;
}
export function mountProbe() {
  setApiDefaults();
  const host = document.createElement('div');
  host.id = 'p0-probe';
  host.style.cssText = 'position:fixed;inset:0;z-index:10000;background:white;overflow:auto;padding:24px';
  document.body.appendChild(host);
  createRoot(host).render(
    <I18nProvider i18n={i18n}>
      <MantineProvider><Notifications />
        <ApiProvider api={api} client={client}>
          <MemoryRouter><Probe /></MemoryRouter>
        </ApiProvider>
      </MantineProvider>
    </I18nProvider>
  );
}
