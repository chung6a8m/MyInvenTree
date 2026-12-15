// Part-only landing in the actual pinned React router; preserve the
// read-only P1 bootstrap and label metadata regression entry.
import { ApiEndpoints } from '@lib/enums/ApiEndpoints';
import { UserRoles } from '@lib/enums/Roles';
import type { ApiFormFieldSet } from '@lib/types/Forms';
import { Alert, Button, Group, Stack, TextInput, Title } from '@mantine/core';
import { useMemo, useState } from 'react';
import { OptionsApiForm } from '../../components/forms/ApiForm';
import { GlobalSettingList, UserSettingList } from '../../components/settings/SettingList';
import Task13ParameterPanel, { task13CanView } from './Task13ParameterPanel';
import { PartListTable } from '../../tables/part/PartTable';
import { useUserState } from '../../states/UserState';

export default function P1MetadataPage() {
  const user = useUserState();
  const [part, setPart] = useState('');
  const [template, setTemplate] = useState('');
  const [context, setContext] = useState<{ plugin: string; template: number; items: number[] } | null>(null);
  const labelFields = useMemo<ApiFormFieldSet>(() => ({
    plugin: { hidden: true }, template: { hidden: true }, items: { hidden: true },
    machine: {}, driver_options: {}
  }), []);
  const validId = (value: string) => /^[1-9][0-9]*$/.test(value) && Number.isSafeInteger(Number(value));
  if (!user.isLoggedIn() || !user.hasViewRole(UserRoles.part)) {
    return <Alert color='orange'>Part metadata is not available to this account.</Alert>;
  }
  return <Stack>
    <Title order={2}>Parts — Catalog</Title>
    <Alert color='blue'>Part catalog is available. Inventory, sourcing and label printing remain unavailable.</Alert>
    <PartListTable enableImport={false} />
    {task13CanView(user.user, 'template') && <Task13ParameterPanel kind='template' />}
    {user.user?.permissions?.label_metadata?.includes('view') && <Stack>
      <Title order={3}>Label metadata preview</Title>
      <TextInput label='Part ID' value={part} onChange={event => { setPart(event.currentTarget.value); setContext(null); }} />
      <TextInput label='Metadata template ID' value={template} onChange={event => { setTemplate(event.currentTarget.value); setContext(null); }} />
      <Group>
        <Button disabled={!validId(part) || !validId(template)}
          onClick={() => setContext({ plugin: 'inventreelabelmachine', template: Number(template), items: [Number(part)] })}>
          Preview label options
        </Button>
      </Group>
      {context && <OptionsApiForm key={JSON.stringify(context)} opened props={{
        url: '/api/label/print/', method: 'POST', initialData: context,
        fields: labelFields, submitText: 'Print (unavailable)'
      }} />}
    </Stack>}
    <GlobalSettingList heading='Read-only global settings' keys={['PART_ENABLE_REVISION', 'LABEL_ENABLE']} />
    <UserSettingList heading='Read-only display preferences' keys={['STICKY_HEADER', 'DATE_DISPLAY_FORMAT']} />
  </Stack>;
}
