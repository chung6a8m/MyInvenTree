import { Alert, Anchor, Badge, Button, Group, Skeleton, Stack, Text, Title } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { useNavigate, useParams } from 'react-router-dom';
import { ApiEndpoints } from '@lib/enums/ApiEndpoints';
import { apiUrl } from '@lib/functions/Api';
import { useApi } from '../../contexts/ApiContext';
import Task15CompanySourcingPanels from './Task15CompanySourcingPanels';
import { companyFields } from '../../forms/CompanyForms';
import { useDeleteApiFormModal, useEditApiFormModal } from '../../hooks/UseForm';
import { useInstance } from '../../hooks/UseInstance';

export default function Task14CompanyDetail() {
  const { id } = useParams();
  const navigate = useNavigate();
  const api = useApi();
  const { instance: company, refreshInstance, instanceQuery } = useInstance({
    endpoint: ApiEndpoints.company_list,
    pk: id,
    params: {},
    refetchOnMount: true
  });
  const actions = useQuery({
    queryKey: ['task14-company-detail-actions', id],
    enabled: !!company?.pk,
    retry: false,
    refetchOnMount: 'always',
    queryFn: async () => (await api.options(apiUrl(ApiEndpoints.company_list, company.pk))).data?.actions ?? {}
  });
  const canChange = actions.isSuccess && !actions.isFetching && !!actions.data?.PUT;
  const canDelete = actions.isSuccess && !actions.isFetching && !!actions.data?.DELETE;
  const edit = useEditApiFormModal({
    url: ApiEndpoints.company_list,
    pk: company?.pk,
    title: 'Edit Company',
    fields: companyFields(),
    onFormSuccess: () => { refreshInstance(); void actions.refetch(); }
  });
  const remove = useDeleteApiFormModal({
    url: ApiEndpoints.company_list,
    pk: company?.pk,
    title: 'Delete Company',
    onFormSuccess: () => navigate('/company/')
  });

  if (instanceQuery.isFetching) return <Skeleton />;
  if (instanceQuery.isError || !company?.pk) {
    return <Alert color='red'>Company is not available to this account or no longer exists.</Alert>;
  }

  return <>
    {edit.modal}
    {remove.modal}
    <Stack data-testid='task14-company-detail'>
      <Group justify='space-between' align='center'>
        <Title order={2}>Company: {company.name}</Title>
        <Group>
          {canChange && <Button aria-label='task14-edit-company' onClick={edit.open}>Edit Company</Button>}
          {canDelete && <Button aria-label='task14-delete-company' color='red' onClick={remove.open}>Delete Company</Button>}
        </Group>
      </Group>
      {company.active === false && <Badge color='red'>Inactive</Badge>}
      <Title order={3}>Company details</Title>
      <Text><strong>Description:</strong> {company.description || '—'}</Text>
      <Text><strong>Website:</strong> {company.website
        ? <Anchor href={company.website} target='_blank' rel='noreferrer'>{company.website}</Anchor> : '—'}</Text>
      <Text><strong>Link:</strong> {company.link || '—'}</Text>
      <Text><strong>Phone:</strong> {company.phone || '—'}</Text>
      <Text><strong>Email:</strong> {company.email || '—'}</Text>
      <Text><strong>Contact:</strong> {company.contact || '—'}</Text>
      <Text><strong>Tax ID:</strong> {company.tax_id || '—'}</Text>
      <Text><strong>Currency:</strong> {company.currency}</Text>
      <Text><strong>Supplier:</strong> {company.is_supplier ? 'Yes' : 'No'}</Text>
      <Text><strong>Manufacturer:</strong> {company.is_manufacturer ? 'Yes' : 'No'}</Text>
      <Text><strong>Customer:</strong> {company.is_customer ? 'Yes' : 'No'}</Text>
      <Text><strong>Internal:</strong> {company.is_internal ? 'Yes' : 'No'}</Text>
      <Text size='xs' c='dimmed'>Company scalar fields (Task 14) and authorized sourcing records (Task 15). Contacts, addresses, attachments, notes and reporting remain unavailable.</Text>
      <Task15CompanySourcingPanels companyId={company.pk} isManufacturer={!!company.is_manufacturer} isSupplier={!!company.is_supplier} />
    </Stack>
  </>;
}
