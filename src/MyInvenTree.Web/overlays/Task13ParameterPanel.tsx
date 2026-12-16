// Task 13 only: use the pinned API client and exact server OPTIONS actions.
// Never expose bulk mutations, import or arbitrary model types.
import { Alert, Button, Checkbox, Group, Stack, TextInput, Title } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { useApi } from '../../contexts/ApiContext';
import { useUserState } from '../../states/UserState';

type Kind = 'template' | 'assignment' | 'value';
const routes = {
  template: '/api/parameter/template/',
  assignment: '/api/part/category/parameters/',
  value: '/api/parameter/'
};
const resources = { template: 'parametertemplate', assignment: 'partcategoryparametertemplate', value: 'parameter' };
const fields = {
  template: ['name', 'description', 'units', 'choices', 'checkbox', 'unique', 'enabled'],
  assignment: ['template', 'default_value'],
  value: ['template', 'data', 'note']
};
const labels: Record<string, string> = {
  name: 'Name', description: 'Description', units: 'Units', choices: 'Choices (comma separated)',
  checkbox: 'Checkbox', unique: 'Uniqueness', enabled: 'Enabled', template: 'Template',
  default_value: 'Default value', data: 'Data', note: 'Note'
};
export function task13CanView(user: unknown, kind: Kind): boolean {
  const profile = user as { permissions?: Record<string, string[]> } | undefined;
  return profile?.permissions?.[resources[kind]]?.includes('view') === true;
}
function message(error: any) {
  const data = error?.response?.data;
  if (error?.response?.status === 403 || error?.response?.status === 404)
    return 'Permission denied or record no longer available.';
  return data && typeof data === 'object'
    ? Object.entries(data).map(([k, v]) => k + ': ' + String(v)).join('; ')
    : 'Request failed. Refresh and try again.';
}
export default function Task13ParameterPanel({ kind, parentId }: { kind: Kind; parentId?: number }) {
  const api = useApi();
  const user = useUserState();
  const route = routes[kind];
  const enabled = task13CanView(user.user, kind) && (kind === 'template' || !!parentId);
  const scope = kind === 'assignment' ? '?category=' + parentId + '&cascade=false'
    : kind === 'value' ? '?model_type=part&model_id=' + parentId : '';
  const key = ['task13', user.user?.pk, kind, parentId];
  const [selected, setSelected] = useState<number>();
  const [mode, setMode] = useState<'create' | 'edit'>();
  const [draft, setDraft] = useState<Record<string, any>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [confirmDelete, setConfirmDelete] = useState(false);
  const list = useQuery({
    queryKey: [...key, 'rows'], enabled, retry: false, refetchOnMount: 'always',
    queryFn: async () => (await api.get(route + scope)).data as any[]
  });
  const collection = useQuery({
    queryKey: [...key, 'collection'], enabled, retry: false, refetchOnMount: 'always',
    queryFn: async () => (await api.options(route + scope)).data.actions
  });
  const detail = useQuery({
    queryKey: [...key, 'detail', selected], enabled: enabled && selected !== undefined,
    retry: false, refetchOnMount: 'always',
    queryFn: async () => (await api.options(route + selected + '/')).data.actions
  });
  const templates = useQuery({
    queryKey: [...key, 'templates'], enabled: enabled && kind !== 'template' && mode === 'create',
    retry: false, refetchOnMount: 'always',
    queryFn: async () => (await api.get(routes.template + '?for_model=part&enabled=true')).data as any[]
  });
  const rows = list.isSuccess ? list.data : [];
  const row = rows.find(item => item.pk === selected);
  const create = collection.isSuccess && !collection.isFetching ? collection.data?.POST : undefined;
  const actions = detail.isSuccess && !detail.isFetching && row ? detail.data : undefined;
  const schema = mode === 'create' ? create : mode === 'edit' ? actions?.PUT : undefined;
  const writable = fields[kind].filter(field => schema?.[field] && !schema[field].read_only);
  const chosenTemplate = mode === 'edit' ? row?.template_detail :
    (templates.data ?? []).find(item => item.pk === Number(draft.template));
  const choices = String(chosenTemplate?.choices ?? '').split(',').map(s => s.trim()).filter(Boolean);
  function open(next: 'create' | 'edit') {
    const source = next === 'create' ? create : actions?.PUT;
    if (!source) return;
    setDraft(Object.fromEntries(fields[kind].map(field => [
      field, (next === 'edit' ? row?.[field] : source[field]?.default)
        ?? (field === 'enabled' ? true : field === 'checkbox' ? false : field === 'unique' ? 0 : '')
    ])));
    setMode(next); setError(''); setConfirmDelete(false);
  }
  async function save(deleting = false) {
    if (busy || (deleting ? !actions?.DELETE : !schema)) return;
    setBusy(true); setError('');
    try {
      const creating = !deleting && mode === 'create';
      const target = creating ? route : route + selected + '/';
      const context = creating && kind !== 'template'
        ? scope + '&template=' + encodeURIComponent(String(draft.template)) : creating ? scope : '';
      const fresh = (await api.options(target + context)).data.actions;
      const action = deleting ? 'DELETE' : creating ? 'POST' : 'PUT';
      if (!fresh?.[action]) throw new Error('Denied');
      if (deleting) await api.delete(target);
      else {
        const payload: Record<string, any> = {};
        for (const field of writable) {
          const value = ['template', 'unique'].includes(field) ? Number(draft[field]) : draft[field];
          if (!creating && value === row?.[field]) continue;
          if (!fresh[action][field] || fresh[action][field].read_only)
            throw new Error('The form is no longer writable. Refresh and try again.');
          payload[field] = value;
        }
        if (creating) {
          if (kind === 'template') payload.model_type = 'part.part';
          if (kind === 'assignment') payload.category = parentId;
          if (kind === 'value') { payload.model_type = 'part.part'; payload.model_id = parentId; }
          await api.post(target, payload);
        } else await api.patch(target, payload);
      }
      setSelected(undefined); setMode(undefined); setConfirmDelete(false);
      await Promise.all([list.refetch(), collection.refetch()]);
    } catch (e) {
      setError(message(e)); await Promise.all([list.refetch(), collection.refetch()]);
      if (selected !== undefined) await detail.refetch();
    } finally { setBusy(false); }
  }
  if (!enabled) return null;
  const title = kind === 'template' ? 'Parameter templates' : kind === 'assignment' ? 'Category parameter defaults' : 'Part parameters';
  return <Stack data-testid={'task13-' + kind + '-panel'}>
    <Title order={3}>{title}</Title>
    <Group>
      <Button variant='default' disabled={busy} onClick={() => { setSelected(undefined); setMode(undefined); setConfirmDelete(false); void list.refetch(); void collection.refetch(); }}>Refresh parameters</Button>
      {create && <Button disabled={busy} onClick={() => open('create')}>Create {kind === 'template' ? 'template' : kind === 'assignment' ? 'default' : 'parameter'}</Button>}
    </Group>
    {(list.isError || collection.isError) && <Alert color='red'>{message(list.error || collection.error)}</Alert>}
    {list.isSuccess && <table style={{ width: '100%', textAlign: 'left' }}>
      <thead><tr><th>Template</th><th>{kind === 'template' ? 'Units' : 'Value'}</th><th>Action</th></tr></thead>
      <tbody>{rows.map(item => <tr key={item.pk}>
        <td>{item.name ?? item.template_detail?.name ?? item.template}</td>
        <td><span>{kind === 'template' ? item.units : kind === 'assignment' ? item.default_value : item.data}</span>
          {kind === 'value' && item.data_numeric != null && <div>Normalized: {String(item.data_numeric)} {item.template_detail?.units}</div>}</td>
        <td><Button variant='subtle' disabled={busy} onClick={() => { setSelected(item.pk); setMode(undefined); setConfirmDelete(false); setError(''); }}>Select {item.name ?? item.template_detail?.name ?? item.pk}</Button></td>
      </tr>)}</tbody></table>}
    {row && <Group>
      {actions?.PUT && <Button disabled={busy} onClick={() => open('edit')}>Edit selected</Button>}
      {actions?.DELETE && <Button color='red' disabled={busy} onClick={() => { setMode(undefined); setConfirmDelete(true); }}>Delete selected</Button>}
    </Group>}
    {confirmDelete && actions?.DELETE && <Group>
      <Button color='red' disabled={busy} onClick={() => void save(true)}>Confirm delete</Button>
      <Button variant='default' onClick={() => setConfirmDelete(false)}>Cancel</Button>
    </Group>}
    {mode && schema && <form data-testid={'task13-' + kind + '-form'} onSubmit={event => { event.preventDefault(); void save(); }}><Stack>
      {writable.map(field => {
        const set = (value: any) => setDraft(old => ({ ...old, [field]: value }));
        if (field === 'checkbox' || field === 'enabled')
          return <Checkbox key={field} label={labels[field]} checked={draft[field] === true} onChange={e => set(e.currentTarget.checked)} />;
        if (field === 'template' || field === 'unique')
          return <label key={field}>{labels[field]} <select aria-label={labels[field]} required value={String(draft[field] ?? '')} onChange={e => set(e.currentTarget.value)}>
            {field === 'template' ? <><option value=''>Select template</option>{(templates.data ?? []).map(t => <option key={t.pk} value={t.pk}>{t.name}</option>)}</> :
              <><option value='0'>None</option><option value='1'>Per model type</option><option value='2'>Global</option></>}
          </select></label>;
        if ((field === 'data' || field === 'default_value') && (chosenTemplate?.checkbox || choices.length > 0))
          return <label key={field}>{labels[field]} <select aria-label={labels[field]}
            required={schema[field]?.required} value={String(draft[field] ?? '')} onChange={e => set(e.currentTarget.value)}>
            <option value=''>{field === 'default_value' ? 'Blank default' : 'Select value'}</option>
            {(chosenTemplate?.checkbox ? ['True', 'False'] : choices).map(choice => <option key={choice} value={choice}>{choice}</option>)}
          </select></label>;
        // Mantine appends a visual asterisk to required labels. Keep the
        // accessible name stable for both required and optional fields.
        return <TextInput key={field} label={labels[field]} aria-label={labels[field]} required={schema[field]?.required && !(mode === 'edit' && row?.[field] === '')}
          maxLength={schema[field]?.max_length} value={String(draft[field] ?? '')} onChange={e => set(e.currentTarget.value)} />;
      })}
      {templates.isError && <Alert color='red'>{message(templates.error)}</Alert>}
      <Group><Button type='submit' loading={busy}>Save parameters</Button><Button type='button' variant='default' disabled={busy} onClick={() => setMode(undefined)}>Cancel</Button></Group>
    </Stack></form>}
    {error && <Alert color='red'>{error}</Alert>}
  </Stack>;
}
