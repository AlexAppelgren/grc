import { fireEvent, render, screen } from '@testing-library/react';
import { AxiosError, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios';
import { describe, expect, it, vi } from 'vitest';

import { Button, ButtonBar } from './Button';
import { CheckGroup, CheckRow, Field, Select, TextArea, TextInput } from './Field';
import { Modal } from './Modal';
import { PageHead } from './PageHead';
import { Meta, Panel, Row, Rows } from './Panel';
import { ErrorState, LoadingState, NotFoundScreen, ProblemAlert, StatusLine } from './States';

// The prototype primitives the chunk 1 screens share: shape, states and the
// problem alert's branches. Copy is read from the English catalog.

function axiosError(status: number | undefined, data: unknown): AxiosError {
  const config = { headers: {} } as InternalAxiosRequestConfig;
  const response = status === undefined ? undefined : ({ status, data, statusText: '', headers: {}, config } as AxiosResponse);
  return new AxiosError('x', String(status), config, undefined, response);
}

describe('Button and ButtonBar', () => {
  it('renders the variants and sizes as a button of type button by default', () => {
    render(
      <ButtonBar>
        <Button variant="outline" size="small">
          one
        </Button>
        <Button variant="danger">two</Button>
        <Button type="submit">three</Button>
      </ButtonBar>,
    );
    expect(screen.getByRole('button', { name: 'one' })).toHaveAttribute('type', 'button');
    expect(screen.getByRole('button', { name: 'three' })).toHaveAttribute('type', 'submit');
    expect(screen.getByRole('button', { name: 'two' }).className).toContain('text-negative');
    // The danger hover fill is its own token, because dark needs a deeper one
    // to keep the label at AA (theme.css --negative-hover).
    expect(screen.getByRole('button', { name: 'two' }).className).toContain('hover:bg-negative-hover');
    // The primary is last in DOM order, so it sits on the right (playbook 6.8).
    const buttons = screen.getAllByRole('button');
    expect(buttons.at(-1)).toHaveTextContent('three');
  });

  it('has the foundations shape: 36px, 6px radius, body at 500, never fully rounded', () => {
    render(
      <>
        <Button>primary</Button>
        <Button variant="outline">outline</Button>
        <Button variant="ghost">ghost</Button>
        <Button size="small">small</Button>
      </>,
    );
    const primary = screen.getByRole('button', { name: 'primary' }).className;
    for (const token of ['h-9', 'px-4', 'rounded-control', 'text-body', 'font-medium', 'bg-button']) expect(primary).toContain(token);
    expect(primary).not.toContain('rounded-full');
    expect(screen.getByRole('button', { name: 'outline' }).className).toContain('border-line-control');
    expect(screen.getByRole('button', { name: 'ghost' }).className).toContain('border-transparent');
    expect(screen.getByRole('button', { name: 'small' }).className).toContain('h-8');
  });
});

describe('Field family', () => {
  it('wires label, hint and error to the control', () => {
    render(
      <Field id="f" label="Name" hint="Real constraint" error="Missing">
        <TextInput id="f" placeholder="e.g. x" />
      </Field>,
    );
    expect(screen.getByLabelText('Name')).toHaveAttribute('placeholder', 'e.g. x');
    expect(screen.getByText('Real constraint')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Missing');
    // The control points at both texts, so a screen reader reads them on focus.
    expect(screen.getByLabelText('Name')).toHaveAccessibleDescription('Real constraint Missing');
    expect(screen.getByLabelText('Name')).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByLabelText('Name')).not.toHaveAttribute('aria-required');
  });

  it('marks a required field for the eye and for a screen reader, once each', () => {
    render(
      <Field id="r" label="Reason" required>
        <TextArea id="r" />
      </Field>,
    );
    const control = screen.getByLabelText('Reason');
    expect(control).toHaveAttribute('aria-required', 'true');
    expect(control).not.toHaveAttribute('aria-describedby');
    expect(control).not.toHaveAttribute('aria-invalid');
    expect(screen.getByText('Required')).toHaveAttribute('aria-hidden', 'true');
  });

  it('ties a select to its hint, and lets a control keep a description of its own', () => {
    render(
      <>
        <Field id="s" label="Kind" hint="Pick one">
          <Select id="s">
            <option value="a">A</option>
          </Select>
        </Field>
        <Field id="own" label="Own" hint="Field hint" error="Refused">
          <TextInput id="own" aria-describedby="own-hint" aria-invalid={false} />
        </Field>
      </>,
    );
    expect(screen.getByLabelText('Kind')).toHaveAccessibleDescription('Pick one');
    expect(screen.getByLabelText('Own')).toHaveAccessibleDescription('Field hint');
    expect(screen.getByLabelText('Own')).toHaveAttribute('aria-invalid', 'false');
  });

  it('renders a bare field and a bare group without hint or error', () => {
    render(
      <>
        <Field id="bare" label="Bare">
          <TextInput id="bare" />
        </Field>
        <CheckGroup legend="Group">
          <CheckRow id="c" label="Only" checked={false} />
        </CheckGroup>
      </>,
    );
    expect(screen.getByLabelText('Bare')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    fireEvent.click(screen.getByLabelText('Only'));
  });

  it('renders textarea and select', () => {
    render(
      <>
        <TextArea aria-label="notes" />
        <Select aria-label="pick">
          <option value="a">A</option>
        </Select>
      </>,
    );
    expect(screen.getByLabelText('notes').tagName).toBe('TEXTAREA');
    expect(screen.getByLabelText('pick').tagName).toBe('SELECT');
  });

  it('reads the group hint under the legend, before the first option, and describes the fieldset with it', () => {
    const { container } = render(
      <CheckGroup legend="Regimes" hint="Not restricted: every option applies.">
        <CheckRow id="r" label="AML" checked={false} />
      </CheckGroup>,
    );
    const hint = screen.getByText('Not restricted: every option applies.');
    expect(hint.id).not.toBe('');
    expect(container.querySelector('fieldset')).toHaveAttribute('aria-describedby', hint.id);
    // The rule is heard before the options, not after the last one.
    expect(hint.compareDocumentPosition(screen.getByLabelText('AML')) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it('leaves the fieldset undescribed when the group has no hint', () => {
    const { container } = render(
      <CheckGroup legend="Regimes">
        <CheckRow id="r" label="AML" checked={false} />
      </CheckGroup>,
    );
    expect(container.querySelector('fieldset')).not.toHaveAttribute('aria-describedby');
  });

  it('check rows report changes and a group shows its error', () => {
    const onChange = vi.fn();
    render(
      <CheckGroup legend="Roles" hint="Pick some" error="Pick at least one role.">
        <CheckRow id="r1" label="Reader" hint="Reads" checked={false} onChange={onChange} />
        <CheckRow id="r2" label="Admin" checked disabled />
      </CheckGroup>,
    );
    fireEvent.click(screen.getByLabelText(/Reader/));
    expect(onChange).toHaveBeenCalledWith(true);
    expect(screen.getByLabelText(/Admin/)).toBeDisabled();
    expect(screen.getByRole('alert')).toHaveTextContent('Pick at least one role.');
    expect(screen.getByText('Pick some')).toBeInTheDocument();
  });
});

describe('PageHead', () => {
  it('holds the actions in an ml-auto wrapper, so an action that wraps stays on the right', () => {
    render(<PageHead title="Regulatory scope" actions={<Button variant="danger">Propose a change</Button>} />);
    expect(screen.getByRole('button', { name: 'Propose a change' }).parentElement?.className).toContain('ml-auto');
  });
});

describe('Panel, Rows, Row, Meta', () => {
  it('renders a titled panel as a hairline card with no sand fill, and rows', () => {
    render(
      <>
        <Panel title="Profile">body</Panel>
        <Panel>card</Panel>
        <Rows>
          <Row>
            <Meta>meta</Meta>
          </Row>
        </Rows>
      </>,
    );
    expect(screen.getByRole('heading', { name: 'Profile' })).toBeInTheDocument();
    const card = screen.getByText('card').className;
    expect(card).toContain('rounded-card');
    expect(card).toContain('border-line');
    expect(card).not.toContain('sand');
    expect(screen.getByText('meta')).toBeInTheDocument();
  });
});

describe('Modal', () => {
  it('renders an accessible dialog with title and description when open', () => {
    const onOpenChange = vi.fn();
    render(
      <Modal open onOpenChange={onOpenChange} title="Confirm with your passkey" description="Body">
        <p>inside</p>
      </Modal>,
    );
    expect(screen.getByRole('dialog', { name: 'Confirm with your passkey' })).toBeInTheDocument();
    expect(screen.getByText('Body')).toBeInTheDocument();
    expect(screen.getByText('inside')).toBeInTheDocument();
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it('gives two open dialogs a description each', () => {
    render(
      <>
        <Modal open onOpenChange={() => undefined} title="Under" description="The first body">
          <p>one</p>
        </Modal>
        <Modal open onOpenChange={() => undefined} title="Over" description="The second body">
          <p>two</p>
        </Modal>
      </>,
    );
    const [under, over] = screen.getAllByRole('dialog', { hidden: true }) as [HTMLElement, HTMLElement];
    expect(under).toHaveAccessibleDescription('The first body');
    expect(over).toHaveAccessibleDescription('The second body');
    expect(under.getAttribute('aria-describedby')).not.toBe(over.getAttribute('aria-describedby'));
  });

  it('renders nothing when closed', () => {
    render(
      <Modal open={false} onOpenChange={() => undefined} title="x">
        <p>inside</p>
      </Modal>,
    );
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });
});

describe('States', () => {
  it('loading, error and not found', () => {
    const onRetry = vi.fn();
    render(
      <>
        <LoadingState rows={3} />
        <ErrorState title="Could not load" onRetry={onRetry} />
        <NotFoundScreen />
      </>,
    );
    expect(screen.getByRole('status')).toHaveTextContent('Loading…');
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(onRetry).toHaveBeenCalledOnce();
    expect(screen.getByRole('heading', { name: 'Not found' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to Today' })).toHaveAttribute('href', '/');
  });

  it('error state without retry and not found with its own copy', () => {
    render(
      <>
        <ErrorState title="Nope" />
        <NotFoundScreen body="No such member" backHref="/admin/members" backLabel="Members" />
        <StatusLine tone="positive">Saved.</StatusLine>
      </>,
    );
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
    expect(screen.getByText('No such member')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Members' })).toHaveAttribute('href', '/admin/members');
    expect(screen.getByRole('status')).toHaveTextContent('Saved.');
  });

  it('ProblemAlert renders the screen sentence, the catalog sentence for a code, the 403 grant, the server detail as fallback, network and generic', () => {
    const { rerender } = render(<ProblemAlert error={axiosError(409, { code: 'last_admin', detail: 'Server says' })} codes={{ last_admin: 'Give someone else that role first.' }} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Give someone else that role first.');
    rerender(<ProblemAlert error={axiosError(409, { code: 'other', detail: 'Server says' })} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Server says');
    rerender(<ProblemAlert error={axiosError(403, { code: 'permission_denied', detail: 'Only security', requiredPermission: 'security.manage' })} />);
    // A code the catalog knows is said in the reader's language, never in the server's English.
    expect(screen.getByRole('alert')).toHaveTextContent('Your role does not include what this needs. Ask your administrator if you think it should. Needs security manage');
    expect(screen.getByRole('alert')).not.toHaveTextContent('Only security');
    rerender(<ProblemAlert error={axiosError(409, { code: 'stale_write', detail: 'Someone changed this gap since you read it.' })} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Someone changed this first. Reload and make your change again.');
    // A 403 code the catalog does not know: the detail, then the grant; with no detail, the restricted line.
    rerender(<ProblemAlert error={axiosError(403, { code: 'tenant_reach_off', detail: 'Reads the library alone.', requiredPermission: 'agents.manage' })} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Reads the library alone. Needs agents manage');
    rerender(<ProblemAlert error={axiosError(403, { code: 'tenant_reach_off' })} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Your role does not include what this page needs.');
    // A code raised for many reasons: the catalog says what kind of refusal it is, and the server's line, which alone names the limit, stays visible.
    rerender(<ProblemAlert error={axiosError(422, { code: 'validation_error', detail: 'A name is at most 200 characters.', errors: [{ field: 'name', code: 'too_long', detail: 'A name is at most 200 characters.' }] })} />);
    expect(screen.getByRole('alert')).toHaveTextContent('A text is shorter or longer than allowed. The server’s answer: “A name is at most 200 characters.”');
    rerender(<ProblemAlert error={axiosError(409, { code: 'invalid_transition', detail: 'Only a closed gap can be reopened.' })} />);
    expect(screen.getByRole('alert')).toHaveTextContent('That step cannot be taken from where this stands now. Reload to see where it stands. The server’s answer: “Only a closed gap can be reopened.”');
    rerender(<ProblemAlert error={axiosError(undefined, undefined)} />);
    expect(screen.getByRole('alert')).toHaveTextContent('The server could not be reached.');
    rerender(<ProblemAlert error={axiosError(500, {})} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Something went wrong. Try again.');
    rerender(<ProblemAlert error={new Error('boom')} />);
    expect(screen.getByRole('alert')).toHaveTextContent('boom');
    rerender(<ProblemAlert error={new Error('')} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Something went wrong. Try again.');
    rerender(<ProblemAlert error={axiosError(409, { code: 'x' })} className="custom" />);
    expect(screen.getByRole('alert').className).toBe('custom');
    rerender(<ProblemAlert error={null} />);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    rerender(<ProblemAlert error={undefined} />);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});
